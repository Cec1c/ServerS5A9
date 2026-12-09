using System.Data.Common;
using DfoServer.Game.Accounts;
using DfoServer.Game.Dungeons;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal sealed partial class CharacterRepository
{
    public CardMembership LoadCardMembership(AccountOwners.Lease owner,ushort characterId,DateTimeOffset now) => owner.Execute(() =>
    {
        using var db = database.Open();
        using var tx = db.BeginRead();
        VerifyCardCharacter(db,tx,owner.Account,characterId);
        var result = ReadCardMembership(db,tx,owner.Account,characterId,now);
        tx.Commit();
        return result;
    });

    public CardMembership SetCardMembership(AccountOwners.Lease owner,string name,CardMembershipKind kind,long expires) => owner.Execute(() =>
    {
        if (expires < 0 || !Enum.IsDefined(kind)) throw new InvalidDataException("会员类型或到期时间无效");
        using var db = database.Open();
        using var write = db.BeginWrite("CharacterRepository.SetCardMembership", deferred: true);
        using var tx = write.Transaction;
        var current = Require(db, tx, owner.Account, name);
        int type = kind == CardMembershipKind.BlackDiamond ? CardMembership.BlackDiamondType : CardMembership.DevilContractType;
        var before = current.Inventory;
        var after = before with { AccountWallet = before.AccountWallet.SetContractExpiry(type, expires) };
        bool blackDiamond = kind == CardMembershipKind.BlackDiamond && expires > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (blackDiamond)
            after = after with { StaminaUntil = 0 };
        var plan = new InventoryPlan(before, after, "gm_premium_contract");
        var committed = CommitInventoryInTransaction(db, tx, owner, current, plan);
        if (blackDiamond)
            GrantAccountBlackDiamondFatigue(db, tx, owner.Account, committed.Revision != current.Revision ? current.Id : null);
        var result = ReadCardMembership(db,tx,owner.Account,current.Id,DateTimeOffset.UtcNow);
        tx.Commit();
        return result;
    });

    public long SetAccountContract(AccountOwners.Lease owner, string? name, int contractType, long expires) => owner.Execute(() =>
    {
        if (expires < 0) throw new InvalidDataException("契约到期时间无效");
        if (contractType is CardMembership.BlackDiamondType or CardMembership.DevilContractType)
        {
            string targetName = string.IsNullOrWhiteSpace(name)
                ? (ListRoster(owner).FirstOrDefault()?.Name ?? throw new InvalidDataException("该账号下没有角色，无法设置会员契约"))
                : name;
            var kind = contractType == CardMembership.BlackDiamondType ? CardMembershipKind.BlackDiamond : CardMembershipKind.GoldCard;
            SetCardMembership(owner, targetName, kind, expires);
            return expires;
        }
        using var db = database.Open();
        using var write = db.BeginWrite("CharacterRepository.SetAccountContract", deferred: true);
        using var tx = write.Transaction;
        string? targetChar = string.IsNullOrWhiteSpace(name) ? null : name;
        if (targetChar is null)
        {
            using var q = db.CreateCommand();
            q.Transaction = tx;
            q.CommandText = "SELECT name FROM characters WHERE account=$account ORDER BY slot LIMIT 1";
            q.Parameters.AddWithValue("$account", owner.Account);
            targetChar = q.ExecuteScalar() as string;
        }
        if (targetChar is not null)
        {
            var current = Require(db, tx, owner.Account, targetChar);
            var before = current.Inventory;
            var after = before with { AccountWallet = before.AccountWallet.SetContractExpiry(contractType, expires) };
            var plan = new InventoryPlan(before, after, "gm_contract_" + contractType);
            CommitInventoryInTransaction(db, tx, owner, current, plan);
        }
        else
        {
            var wallet = ReadAccountWallet(db, owner.Account, tx);
            var updated = wallet.SetContractExpiry(contractType, expires);
            using var u = db.CreateCommand();
            u.Transaction = tx;
            u.CommandText = """
                INSERT INTO account_wallets(account,revision,premium_contracts) VALUES($account,1,$contracts)
                ON CONFLICT(account) DO UPDATE SET revision=revision+1, premium_contracts=$contracts
                """;
            u.Parameters.AddWithValue("$account", owner.Account);
            u.Parameters.AddWithValue("$contracts", System.Text.Json.JsonSerializer.Serialize(updated.PremiumContracts));
            u.ExecuteNonQuery();
        }
        // 27 号达人契约同时同步旧表 account_expert_contracts，避免清空时旧表覆盖生效值。
        if (contractType == 27)
        {
            using var exCmd = db.CreateCommand();
            exCmd.Transaction = tx;
            exCmd.CommandText = "INSERT INTO account_expert_contracts(account,expires_at) VALUES($account,$expires) ON CONFLICT(account) DO UPDATE SET expires_at=$expires";
            exCmd.Parameters.AddWithValue("$account", owner.Account);
            exCmd.Parameters.AddWithValue("$expires", expires == 0 ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1 : expires);
            exCmd.ExecuteNonQuery();
        }
        tx.Commit();
        return expires;
    });

    static CardMembership ReadCardMembership(DbConnection db,DbTransaction tx,string account,ushort id,DateTimeOffset now)
    {
        using var query = db.CreateCommand();
        query.Transaction = tx;
        query.Parameters.AddWithValue("$account",account);
        var wallet = ReadAccountWallet(db, account, tx);
        int day = CardMembership.ServiceDay(now);
        query.Parameters.AddWithValue("$id",id);
        query.Parameters.AddWithValue("$day",day);
        query.CommandText = "SELECT used FROM character_gold_card_uses WHERE character_id=$id AND account=$account AND service_day=$day";
        int used = query.ExecuteScalar() is long value ? checked((int)value) : 0;
        query.CommandText = "SELECT devil_usage FROM characters WHERE id=$id AND account=$account";
        var devilUses = System.Text.Json.JsonSerializer.Deserialize<Game.Inventory.Models.DevilServiceUsage[]>((string)query.ExecuteScalar()!);
        return new(wallet.ContractExpiry(CardMembership.BlackDiamondType), Game.Inventory.Services.DevilContractPolicy.Expiry(wallet, 0),
            wallet.Revision,day,used)
        {
            DevilServiceExpiries = System.Collections.Immutable.ImmutableArray.CreateRange(
                Enumerable.Range(0, 8).Select(slot => Game.Inventory.Services.DevilContractPolicy.Expiry(wallet, slot))),
            DevilServiceUsed = System.Collections.Immutable.ImmutableArray.CreateRange(Enumerable.Range(0, 8)
                .Select(slot => slot == 0 ? checked((byte)used) : Game.Inventory.Services.DevilContractPolicy.ClientUsed(
                    devilUses!.SingleOrDefault(row => row.Slot == slot && row.Day == day))))
        };
    }

    static void GrantAccountBlackDiamondFatigue(DbConnection db, DbTransaction tx, string account, ushort? committedCharacter = null)
    {
        using var query = db.CreateCommand();
        query.Transaction = tx;
        query.Parameters.AddWithValue("$account", account);
        query.Parameters.AddWithValue("$base", CharacterFatigueState.OrdinaryMaximum);
        query.Parameters.AddWithValue("$bonus", CharacterFatigueState.BlackDiamondBonus);
        query.Parameters.AddWithValue("$committed", (object?)committedCharacter ?? DBNull.Value);
        query.CommandText = """
            SELECT EXISTS(SELECT 1 FROM characters WHERE account=$account AND
              (stamina_until>0 OR id IN (SELECT character_id FROM character_fatigue WHERE account=$account AND maximum=$base)))
            """;
        if (query.ExecuteScalar() is 0L) return;
        query.CommandText = """
            UPDATE characters SET revision=revision+1,stamina_until=0
              WHERE account=$account AND ($committed IS NULL OR id<>$committed) AND
                (stamina_until>0 OR id IN (SELECT character_id FROM character_fatigue WHERE account=$account AND maximum=$base));
            UPDATE character_fatigue SET maximum=maximum+$bonus,remaining=remaining+$bonus
              WHERE account=$account AND maximum=$base;
            """;
        query.ExecuteNonQuery();
    }

    static void VerifyCardCharacter(DbConnection db,DbTransaction tx,string account,ushort id)
    {
        using var query = db.CreateCommand();
        query.Transaction = tx;
        query.Parameters.AddWithValue("$account",account);
        query.Parameters.AddWithValue("$id",id);
        query.CommandText = "SELECT count(*) FROM characters WHERE account=$account AND id=$id";
        if (query.ExecuteScalar() is not 1L) throw new InvalidDataException("翻牌会员角色与账号不匹配");
    }
}
