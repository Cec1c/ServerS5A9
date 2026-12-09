using System.Text.Json;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory;

namespace DfoServer.Persistence;

internal sealed partial class CharacterRepository : IQuickSwapStore
{
    internal const string QuickSwapSchema = """
        CREATE TABLE IF NOT EXISTS character_quick_swap(
            character_id INTEGER NOT NULL,
            account TEXT NOT NULL,
            profile INTEGER NOT NULL CHECK(profile BETWEEN 0 AND 5),
            hotkey INTEGER NOT NULL CHECK(hotkey BETWEEN 0 AND 459007),
            items TEXT NOT NULL,
            PRIMARY KEY(character_id,profile),
            FOREIGN KEY(character_id,account) REFERENCES characters(id,account) ON DELETE CASCADE
        );
        """;

    public QuickSwapProfile[] QuickSwap(AccountOwners.Lease owner, Character selected, QuickSwapRequest request,
        QuickSwapItem[]? captured) => owner.Execute(() =>
    {
        using var db = database.Open();
        bool mutate = request.Action is 3 or 5 || request.Action == 1 && captured is not null;
        using var write = mutate ? db.BeginWrite("CharacterRepository.QuickSwap") : null;
        using var tx = write?.Transaction ?? db.BeginRead();
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.Parameters.AddWithValue("$id", selected.Id);
        command.Parameters.AddWithValue("$account", owner.Account);
        command.CommandText = "SELECT revision FROM characters WHERE id=$id AND account=$account";
        if (command.ExecuteScalar() is not long revision || revision != selected.Revision)
            throw new InvalidOperationException("换装方案角色归属或版本已变化");

        var profiles = Enumerable.Repeat(QuickSwapProfile.Empty, 6).ToArray();
        command.CommandText = "SELECT profile,hotkey,items FROM character_quick_swap WHERE character_id=$id AND account=$account";
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var saved = JsonSerializer.Deserialize<QuickSwapItem[]>(reader.GetString(2)) ??
                    throw new InvalidDataException("换装方案存档为空");
                if (saved.Length > 29 || !saved.Select(x => x.Part).SequenceEqual(saved.Select(x => x.Part).Distinct().Order()) ||
                    saved.Any(x => !QuickSwapProfile.Parts.Contains(x.Part) || x.ItemId <= 0 || x.Fingerprint?.Length != 64))
                    throw new InvalidDataException("换装方案存档部位或物品无效");
                profiles[reader.GetInt32(0)] = new(checked((uint)reader.GetInt64(1)), saved);
            }
        }
        if (mutate)
        {
            int page = request.Profile;
            command.Parameters.AddWithValue("$page", page);
            if (request.Action == 3)
            {
                profiles[page] = QuickSwapProfile.Empty;
                command.CommandText = "DELETE FROM character_quick_swap WHERE character_id=$id AND account=$account AND profile=$page";
            }
            else
            {
                profiles[page] = request.Action == 1
                    ? profiles[page] with { Items = captured! }
                    : profiles[page] with { Key = request.Argument };
                command.Parameters.AddWithValue("$key", (long)profiles[page].Key);
                command.Parameters.AddWithValue("$items", JsonSerializer.Serialize(profiles[page].Items));
                command.CommandText = """
                    INSERT INTO character_quick_swap(character_id,account,profile,hotkey,items)
                    VALUES($id,$account,$page,$key,$items)
                    ON CONFLICT(character_id,profile) DO UPDATE SET hotkey=excluded.hotkey,items=excluded.items
                    """;
            }
            command.ExecuteNonQuery();
        }
        tx.Commit();
        return profiles;
    });
}
