using System.Data.Common;
using DfoServer.Game.Characters;
using DfoServer.Game.CollectBox;
using DfoServer.Game.Inventory.Models;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal sealed partial class CharacterRepository
{
    // 同一读事务内只装载榜单所需的角色、穿戴行和收集箱。离线角色也在范围内。
    public Character[] ReadFameRoster(ushort? only, CancellationToken stop)
    {
        using var db = database.Open();
        using var tx = db.BeginRead();
        return ReadFameRoster(db, tx, only, stop);
    }

    internal static Character[] ReadFameRoster(DbConnection db, DbTransaction tx, ushort? only, CancellationToken stop)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        string roster = only.HasValue ? "SELECT * FROM characters WHERE id=$id" : "SELECT * FROM characters ORDER BY level DESC,id LIMIT 5000";
        if (only.HasValue) cmd.Parameters.AddWithValue("$id", only.Value);
        var rosterRows = new Dictionary<ushort, Character>();
        var equipment = new Dictionary<ushort, List<InventoryItem>>();
        var beads = new Dictionary<ushort, List<CollectedBoxItem>>();
        var expirations = new Dictionary<ushort, List<CollectBoxExpiration>>();
        var selected = new Dictionary<ushort, byte>();
        ReadRows(roster, r => { var character = Read(r); rosterRows.Add(character.Id, character); });
        if (rosterRows.Count == 0) return [];
        string ids = only.HasValue ? "SELECT $id" : "SELECT id FROM characters ORDER BY level DESC,id LIMIT 5000";
        ReadRows($"""
            SELECT i.item_uid,s.list_type,s.slot_index,i.item_core,a.detail,p.detail,s.character_id
            FROM character_inventory_slots s JOIN character_inventory_items i ON i.item_uid=s.item_uid
                 AND i.account=s.account AND i.character_id=s.character_id
            LEFT JOIN inventory_avatar_details a ON a.item_uid=i.item_uid
            LEFT JOIN inventory_creature_details p ON p.item_uid=i.item_uid
            WHERE s.list_type=3 AND s.character_id IN ({ids}) ORDER BY s.character_id,s.slot_index
            """, r => Add(equipment, r.GetInt32(6), ReadInventoryItem(r)));
        ReadRows($"SELECT character_id,selected_box FROM character_collectbox_state WHERE character_id IN ({ids})",
            r => selected.Add(checked((ushort)r.GetInt32(0)), checked((byte)r.GetInt32(1))));
        ReadRows($"SELECT character_id,box_index,slot_index,item_id FROM character_collectbox_slots WHERE character_id IN ({ids}) ORDER BY character_id,box_index,slot_index",
            r => Add(beads, r.GetInt32(0), new CollectedBoxItem(checked((byte)r.GetInt32(1)), checked((ushort)r.GetInt32(2)), r.GetInt32(3))));
        ReadRows($"SELECT character_id,box_index,expires_at FROM character_collectbox_expirations WHERE character_id IN ({ids})",
            r => Add(expirations, r.GetInt32(0), new CollectBoxExpiration(checked((byte)r.GetInt32(1)), r.GetInt64(2))));
        return rosterRows.Values.Select(c => c with {
            Inventory = new([.. equipment.GetValueOrDefault(c.Id) ?? []]),
            CollectBox = new(selected.GetValueOrDefault(c.Id), [.. beads.GetValueOrDefault(c.Id) ?? []], [.. expirations.GetValueOrDefault(c.Id) ?? []])
        }).ToArray();

        void ReadRows(string sql, Action<DbDataReader> visit)
        {
            stop.ThrowIfCancellationRequested();
            cmd.CommandText = sql;
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) { stop.ThrowIfCancellationRequested(); visit(reader); }
        }
        static void Add<T>(Dictionary<ushort, List<T>> result, int rawId, T value)
        {
            ushort id = checked((ushort)rawId);
            if (!result.TryGetValue(id, out var list)) result.Add(id, list = []);
            list.Add(value);
        }
    }
}
