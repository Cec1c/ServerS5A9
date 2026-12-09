using System.Data;
using System.Data.Common;
using System.Collections.Immutable;
using System.Globalization;
using DfoServer.Game.Invite;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Mailbox;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal sealed partial class CharacterRepository : IInviteStore
{
    internal static void EnsureInviteSchema(DbConnection db)
    {
        if (db.IsMariaDb()) return;
        using (var check = db.CreateCommand())
        {
            check.CommandText = """
                SELECT count(*) FROM sqlite_schema WHERE
                (type='table' AND name IN ('invite_accounts','invite_signups')) OR
                (type='trigger' AND name='invite_capture_signup') OR
                (type='index' AND name='invite_inviter_clear')
                """;
            if ((long)check.ExecuteScalar()! == 4) return;
        }
        using var write = db.BeginWrite("Invite.EnsureSchema");
        using var tx = write.Transaction;
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS invite_signups(
              account TEXT PRIMARY KEY REFERENCES accounts(account_id), registered_at INTEGER NOT NULL CHECK(registered_at>=0));
            CREATE TRIGGER IF NOT EXISTS invite_capture_signup AFTER INSERT ON accounts BEGIN
              INSERT INTO invite_signups(account,registered_at) VALUES(NEW.account_id,unixepoch());
            END;
            CREATE TABLE IF NOT EXISTS invite_accounts(
              account TEXT PRIMARY KEY REFERENCES accounts(account_id),
              code TEXT NOT NULL UNIQUE,
              inviter TEXT REFERENCES invite_accounts(account), bound_at INTEGER,
              clear_at INTEGER, settlement_id TEXT, clear_character INTEGER, clear_dungeon INTEGER,
              claimed_at INTEGER, claimed_character INTEGER, claimed_role TEXT,
              CHECK(inviter IS NULL OR inviter<>account),
              CHECK((inviter IS NULL)=(bound_at IS NULL)),
              CHECK((clear_at IS NULL)=(settlement_id IS NULL) AND (clear_at IS NULL)=(clear_character IS NULL)),
              CHECK((claimed_at IS NULL)=(claimed_character IS NULL) AND (claimed_at IS NULL)=(claimed_role IS NULL)),
              CHECK(claimed_role IN ('invitee','inviter')));
            CREATE INDEX IF NOT EXISTS invite_inviter_clear ON invite_accounts(inviter,clear_at);
            """;
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    // 仅由团本的正式终局写事务调用。相同结算可以按参与者写多行，同账号保留首份凭据。
    internal static bool RecordInviteSettlement(DbConnection db, DbTransaction tx, string account,
        ushort character, InviteRaidSettlement fact, DateTimeOffset completed)
    {
        if (!fact.Qualifies) return false;
        return RecordInviteClear(db,tx,account,character,fact.SettlementId,completed,(uint)fact.FinalDungeon);
    }

    internal static bool RecordAdvancedInviteClear(DbConnection db, DbTransaction tx, string account,
        Game.Dungeons.DungeonEntryPlan entry, Guid eventId, DateTimeOffset completed)
    {
        if (!InviteRules.QualifiesAdvanced(entry)) return false;
        using var check = db.CreateCommand();
        check.Transaction = tx;
        check.CommandText = """
            SELECT 1 FROM character_dungeon_settlement_receipts r JOIN accounts a ON a.account_id=r.account
            WHERE r.character_id=$id AND r.account=$account AND r.event_id=$event AND r.dungeon_id=$dungeon
            """;
        check.Parameters.AddWithValue("$id",entry.CharacterId);
        check.Parameters.AddWithValue("$account",account);
        check.Parameters.AddWithValue("$event",eventId.ToString("N"));
        check.Parameters.AddWithValue("$dungeon",(long)entry.DungeonId);
        if (check.ExecuteScalar() is null) return false;
        return RecordInviteClear(db,tx,account,entry.CharacterId,eventId,completed,entry.DungeonId);
    }

    static bool RecordInviteClear(DbConnection db, DbTransaction tx, string account, ushort character,
        Guid eventId, DateTimeOffset completed, uint dungeon)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT 1 FROM characters WHERE account=$account AND id=$id";
        cmd.Parameters.AddWithValue("$account", account);
        cmd.Parameters.AddWithValue("$id", character);
        if (cmd.ExecuteScalar() is null) throw new InvalidDataException("团本结算角色不属于参与账号。");
        EnsureInviteAccount(db, tx, account);
        cmd.CommandText = """
            UPDATE invite_accounts SET clear_at=$at, settlement_id=$receipt, clear_character=$id, clear_dungeon=$dungeon
            WHERE account=$account AND clear_at IS NULL
            """;
        cmd.Parameters.AddWithValue("$at", completed.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$receipt", eventId.ToString("N"));
        cmd.Parameters.AddWithValue("$dungeon",(long)dungeon);
        return cmd.ExecuteNonQuery() == 1;
    }

    static void EnsureInviteAccount(DbConnection db, DbTransaction tx, string account)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$account", account);
        cmd.CommandText = "SELECT 1 FROM invite_accounts WHERE account=$account";
        if (cmd.ExecuteScalar() is not null) return;
        cmd.CommandText = "INSERT INTO invite_accounts(account,code) VALUES($account,$code) ON CONFLICT(code) DO NOTHING";
        var code = cmd.Parameters.AddTyped("$code", DbType.String);
        for (int i=0; i<8; i++)
        {
            code.Value = InviteRules.NewCode();
            if (cmd.ExecuteNonQuery() == 1) return;
        }
        throw new InvalidOperationException("邀请码分配失败。");
    }

    static InviteStatus? ReadInvite(DbConnection db, DbTransaction tx, InviteActor actor)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT c.name,s.registered_at,e.code,p.code,e.inviter,e.clear_at,e.claimed_at,e.claimed_role,
              (SELECT count(*) FROM invite_accounts i WHERE i.inviter=a.account_id),
              (SELECT count(*) FROM invite_accounts i WHERE i.inviter=a.account_id AND i.clear_at IS NOT NULL),e.clear_dungeon
            FROM accounts a JOIN characters c ON c.account=a.account_id AND c.id=$id
            LEFT JOIN invite_signups s ON s.account=a.account_id
            LEFT JOIN invite_accounts e ON e.account=a.account_id
            LEFT JOIN invite_accounts p ON p.account=e.inviter
            WHERE a.account_id=$account AND a.disabled=0 AND a.revision=$revision
            """;
        cmd.Parameters.AddWithValue("$account", actor.Account);
        cmd.Parameters.AddWithValue("$id", actor.Character);
        cmd.Parameters.AddWithValue("$revision", actor.CredentialRevision);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) throw InviteError.Unauthorized();
        if (r.IsDBNull(2)) return null;
        long? signup = r.IsDBNull(1) ? null : r.GetInt64(1);
        bool selfClear = !r.IsDBNull(5), claimed = !r.IsDBNull(6);
        int qualified = r.GetInt32(9);
        bool eligible = (!r.IsDBNull(4) && selfClear) || qualified > 0;
        return new(actor.Account,actor.Account,r.GetString(0),FormatTime(signup),InviteRules.IsNew(signup),
            r.GetString(2),Value(3),Value(4),!r.IsDBNull(10) && r.GetInt32(10)==5062,selfClear,
            r.GetInt32(8),qualified,eligible ? 1 : 0,1,eligible && !claimed,
            claimed,Value(7),FormatTime(claimed ? r.GetInt64(6) : null));

        string Value(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
        static string FormatTime(long? unix) => unix.HasValue ? DateTimeOffset.FromUnixTimeSeconds(unix.Value)
            .ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture) : "";
    }

    public InviteStatus GetInviteStatus(InviteActor actor)
    {
        using var db = database.Open();
        using (var read = db.BeginRead())
            if (ReadInvite(db,read,actor) is { } existing) return existing;
        using var write = db.BeginWrite("Invite.AllocateCode");
        using var tx = write.Transaction;
        EnsureInviteAccount(db,tx,actor.Account);
        var result = ReadInvite(db,tx,actor)!;
        tx.Commit();
        return result;
    }

    public InviteStatus BindInvite(InviteActor actor, string normalizedCode, DateTimeOffset now)
    {
        using var db = database.Open();
        using var write = db.BeginWrite("Invite.Bind");
        using var tx = write.Transaction;
        EnsureInviteAccount(db,tx,actor.Account);
        var view = ReadInvite(db,tx,actor)!;
        if (!view.IsNewPlayer) throw new InviteError(403,"仅限 2026年11月26日 00:00 起注册的新玩家填写邀请码。");
        if (view.BoundInviterCode.Length != 0) throw new InviteError(409,"本账号已经绑定过邀请码。");
        if (view.MyCode == normalizedCode) throw new InviteError(400,"不能填写自己的邀请码。");
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = db.IsMariaDb()
            ? """
                UPDATE invite_accounts AS e JOIN invite_accounts i ON i.code=$code
                SET e.inviter=i.account,e.bound_at=$now
                WHERE e.account=$account AND e.inviter IS NULL
                """
            : """
                UPDATE invite_accounts AS e SET inviter=i.account,bound_at=$now FROM invite_accounts i
                WHERE e.account=$account AND e.inviter IS NULL AND i.code=$code
                """;
        cmd.Parameters.AddWithValue("$now",now.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$account",actor.Account);
        cmd.Parameters.AddWithValue("$code",normalizedCode);
        if (cmd.ExecuteNonQuery() != 1) throw new InviteError(404,"未找到对应的邀请码。");
        var result = ReadInvite(db,tx,actor)!;
        tx.Commit();
        return result;
    }

    public InviteStatus ClaimInvite(InviteActor actor, ImmutableArray<InventoryItem> rewards, DateTimeOffset now)
    {
        using var db = database.Open();
        using var write = db.BeginWrite("Invite.Claim");
        using var tx = write.Transaction;
        var view = ReadInvite(db,tx,actor) ?? throw InviteError.Ineligible();
        if (view.Claimed) throw InviteError.Claimed();
        if (!view.CanClaim) throw InviteError.Ineligible();
        if (rewards.IsDefault || !rewards.Select(i=>i.Core.ItemId).SequenceEqual(InviteRewards.ItemIds(view)) ||
            rewards.Any(i=>i.Uid != 0 || i.Core.Count != InviteRewards.Count(i.Core.ItemId) || i.IsExpired(now.ToUnixTimeSeconds())))
            throw new InvalidDataException("邀请奖励附件与清单不符。");
        var recipient = FindMailRecipientById(db,tx,actor.Character);
        if (recipient?.Account != actor.Account) throw InviteError.Unauthorized();
        string role = InviteRewards.AsNewPlayer(view) ? "invitee" : "inviter";
        long unix = now.ToUnixTimeSeconds();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE invite_accounts SET claimed_at=$now,claimed_role=$role,claimed_character=$id
            WHERE account=$account AND claimed_at IS NULL
            """;
        cmd.Parameters.AddWithValue("$now",unix);
        cmd.Parameters.AddWithValue("$account",actor.Account);
        cmd.Parameters.AddWithValue("$role",role);
        cmd.Parameters.AddWithValue("$id",actor.Character);
        if (cmd.ExecuteNonQuery() != 1) throw InviteError.Claimed();
        foreach (var reward in rewards)
        {
            string key = $"invite_event:{actor.Account}:{reward.Core.ItemId}";
            var mail = new MailboxDelivery(key,recipient,"赛丽亚","感谢参与拉新邀请活动，请查收奖励。",0,[reward],unix);
            if (DeliverMailInTransaction(db,tx,mail).Error != MailboxError.None)
                throw new InvalidOperationException("系统邮件投递失败。");
        }
        var result = ReadInvite(db,tx,actor)!;
        tx.Commit();
        return result;
    }
}
