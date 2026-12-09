using System.Data.Common;
using DfoServer.Persistence;
using System.Buffers.Binary;
using System.Collections.Immutable;
using DfoServer.Game.Accounts;
using DfoServer.Game.Activeness;
using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.Game.Mailbox;
using DfoServer.GameWorld.Activeness;
using DfoServer.GameWorld.Items;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal sealed partial class CharacterRepository : IActivityStore
{
    ActivityCatalog? activityCatalog;
    ActivityDungeons? activityDungeons;
    ItemCatalog? activityItems;
    TimeProvider activityClock = TimeProvider.System;
    public void ConfigureActiveness(ActivityCatalog catalog, ActivityDungeons dungeons, ItemCatalog items, TimeProvider? clock)
    {
        if (!database.IsMariaDb)
        {
            using var db = database.Open();
            using var write = db.BeginWrite("Activeness.Install");
            using var tx = write.Transaction;
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS activeness_daily(
                    character_id INTEGER PRIMARY KEY, account TEXT NOT NULL,
                    day INTEGER NOT NULL, fingerprint INTEGER NOT NULL CHECK(fingerprint>0),
                    progress BLOB NOT NULL CHECK(typeof(progress)='blob' AND length(progress)=16),
                    claimed INTEGER NOT NULL CHECK(claimed BETWEEN 0 AND 7),
                    preserved INTEGER NOT NULL CHECK((preserved & ~claimed)=0 AND preserved BETWEEN 0 AND 7),
                    FOREIGN KEY(character_id,account) REFERENCES characters(id,account) ON DELETE CASCADE);
                CREATE TABLE IF NOT EXISTS activeness_events(
                    character_id INTEGER NOT NULL REFERENCES activeness_daily(character_id) ON DELETE CASCADE,
                    task INTEGER NOT NULL CHECK(task BETWEEN 1 AND 8), event_key TEXT NOT NULL,
                    PRIMARY KEY(character_id,task,event_key));
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
        activityCatalog = catalog;
        activityDungeons = dungeons;
        activityItems = items;
        activityClock = clock ?? TimeProvider.System;
    }

    static DbCommand ActivitySql(DbTransaction tx, string sql, params (string, object)[] parameters)
    {
        var cmd = tx.Connection!.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }

    ActivityView ReadActivity(DbTransaction tx, string account, ushort id, int day, out byte preserved)
    {
        var catalog = activityCatalog ?? throw new ActivityException(ActivityStatus.Failed);
        using var query = ActivitySql(tx, "SELECT day,fingerprint,progress,claimed,preserved,account FROM activeness_daily WHERE character_id=$id", ("$id", id));
        using var reader = query.ExecuteReader();
        preserved = 0;
        if (reader.Read())
        {
            if (reader.GetString(5) != account) throw new ActivityException(ActivityStatus.Owner);
            int saved = reader.GetInt32(0);
            if (saved > day || !DateOnly.TryParseExact(saved.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
                throw new InvalidDataException("Invalid activity day");
            if (saved == day)
            {
                var bytes = (byte[])reader[2];
                if (bytes.Length != 16) throw new InvalidDataException("Invalid activity counters");
                ushort[] counts = new ushort[8];
                for (int i = 0; i < counts.Length; i++) counts[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i*2));
                preserved = checked((byte)reader.GetInt32(4));
                return ActivityProgress.Restore(catalog, day, reader.GetInt64(1), counts, checked((byte)reader.GetInt32(3)), ref preserved);
            }
            reader.Close();
            using var remove = ActivitySql(tx, "DELETE FROM activeness_events WHERE character_id=$id", ("$id", id));
            remove.ExecuteNonQuery();
        }
        return new(catalog, day, new ushort[8], 0);
    }

    static void SaveActivity(DbTransaction tx, string account, ushort id, ActivityView state, byte preserved)
    {
        byte[] bytes = new byte[16];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2*i), state.Progress[i]);
        using var cmd = ActivitySql(tx, """
            INSERT INTO activeness_daily(character_id,account,day,fingerprint,progress,claimed,preserved)
            VALUES($id,$account,$day,$fp,$progress,$mask,$prior)
            ON CONFLICT(character_id) DO UPDATE SET day=excluded.day,fingerprint=excluded.fingerprint,
            progress=excluded.progress,claimed=excluded.claimed,preserved=excluded.preserved
            WHERE activeness_daily.account=excluded.account
            """, ("$id", id), ("$account", account), ("$day", state.Day), ("$fp", state.Catalog.Fingerprint),
            ("$progress", bytes), ("$mask", state.Claimed), ("$prior", preserved));
        if (cmd.ExecuteNonQuery() != 1) throw new ActivityException(ActivityStatus.Owner);
    }

    // Caller owns the authoritative gameplay transaction, including its receipt and commit.
    internal void ApplyActivity(DbTransaction tx, string account, ushort id, ushort task, int amount,
        string eventKey, DateTimeOffset occurred)
    {
        if (activityCatalog == null || task == 0 || amount == 0) return;
        if (task > 8 || amount < 0 || string.IsNullOrWhiteSpace(eventKey))
            throw new InvalidDataException("Invalid activity event");
        var now = activityClock.GetUtcNow();
        if (occurred > now) throw new InvalidDataException("Future activity event");
        int day = ActivityProgress.Day(now);
        if (ActivityProgress.Day(occurred) != day) return;
        var view = ReadActivity(tx, account, id, day, out byte preserved);
        int index = task - 1;
        ushort target = view.Catalog.Tasks[index].Target;
        if (view.Progress[index] == target) return;
        SaveActivity(tx, account, id, view, preserved);
        using var insert = ActivitySql(tx, "INSERT INTO activeness_events VALUES($id,$task,$key) ON CONFLICT DO NOTHING",
            ("$id", id), ("$task", task), ("$key", eventKey));
        if (insert.ExecuteNonQuery() == 0) return;
        view.Progress[index] = (ushort)Math.Min(target, (long)view.Progress[index] + amount);
        SaveActivity(tx, account, id, view, preserved);
    }

    // Entry point for the final team reward producer. Its transaction must already own the member's award.
    internal void ApplyActivityRaid(DbTransaction tx, string account, ushort id, string completion,
        DateTimeOffset occurred, bool single, int retries, int mode, int phase, int clears, int minimum)
    {
        if (ActivityDungeons.FinalRaid(single, retries, mode, phase, clears, minimum))
            ApplyActivity(tx, account, id, 4, 1, completion, occurred);
    }

    (ActivityView View, AccountWallet? Wallet) IActivityStore.SettleActivity(AccountOwners.Lease owner,
        ushort character, ulong generation, ActivityRequest request)
    {
        try { return SettleActivity(owner, character, generation, request); }
        catch (Exception error) when (DbErrors.IsDatabaseException(error) && !DbErrors.IsTransientRetryable(error))
        {
            throw new ActivityException(ActivityStatus.Failed, error);
        }
    }

    internal (ActivityView View, AccountWallet? Wallet) SettleActivity(AccountOwners.Lease owner, ushort character,
        ulong generation, ActivityRequest q) => owner.Execute<(ActivityView, AccountWallet?)>(() =>
    {
        var now = activityClock.GetUtcNow();
        int day = ActivityProgress.Day(now);
        using var db = database.Open();
        using var write = db.BeginWrite("Activeness.Settle");
        using var tx = write.Transaction;
        var recipient = FindMailRecipientById(db, tx, character);
        if (recipient == null || recipient.Account != owner.Account ||
            q.Claim != 0 && (q.Character != character || q.Generation != generation))
            throw new ActivityException(ActivityStatus.Owner);
        if (activityCatalog == null) throw new ActivityException(ActivityStatus.Failed);
        if (q.Claim > 3) throw new InvalidDataException("Invalid activity stage");
        if (q.Claim != 0 && (q.Day != day || q.Fingerprint != activityCatalog?.Fingerprint))
            throw new ActivityException(ActivityStatus.Stale);
        var view = ReadActivity(tx, owner.Account, character, day, out byte preserved);
        AccountWallet? wallet = null;
        if (q.Claim != 0)
        {
            int mask = 1 << (q.Claim - 1);
            if ((view.Claimed & mask) != 0) view = view with { Replayed = true };
            else
            {
                var reward = view.Catalog.Rewards[q.Claim - 1];
                if (view.Points < reward.Required) throw new ActivityException(ActivityStatus.NotReady);
                CreditActivity(tx, recipient, owner.Generation, reward.HappyTokens);
                SendActivityReward(tx, recipient, reward, day, now);
                view = view with { Claimed = (byte)(view.Claimed | mask) };
            }
            wallet = ReadAccountWallet(db, owner.Account, tx);
        }
        SaveActivity(tx, owner.Account, character, view, preserved);
        if (ActivityProgress.Day(activityClock.GetUtcNow()) != day) throw new ActivityException(ActivityStatus.Stale);
        tx.Commit();
        return (view, wallet);
    });

    static void CreditActivity(DbTransaction tx, MailboxRecipient to, long generation, uint amount)
    {
        const int kind = (int)CurrencyKind.HappyTokenCera;
        using var query = ActivitySql(tx, "SELECT balance FROM account_currency_balances WHERE account=$a AND currency_kind=$k",
            ("$a", to.Account), ("$k", kind));
        long before = (long?)query.ExecuteScalar() ?? 0;
        int after = checked((int)(before + amount));
        using var credit = ActivitySql(tx, """
            INSERT INTO account_wallets(account,revision) VALUES($a,1)
            ON CONFLICT(account) DO UPDATE SET revision=account_wallets.revision+1;
            INSERT INTO account_currency_balances(account,currency_kind,balance) VALUES($a,$k,$after)
            ON CONFLICT(account,currency_kind) DO UPDATE SET balance=excluded.balance;
            INSERT INTO currency_audit_log(account,character_id,generation,action_name,currency_kind,account_scope,balance_before,balance_after)
            VALUES($a,$id,$g,'private_activity',$k,1,$before,$after);
            """, ("$a", to.Account), ("$id", to.Id), ("$g", generation), ("$k", kind), ("$before", before), ("$after", after));
        credit.ExecuteNonQuery();
    }

    void SendActivityReward(DbTransaction tx, MailboxRecipient to, ActivityReward reward, int day, DateTimeOffset now)
    {
        var items = ImmutableArray.CreateBuilder<InventoryItem>();
        void Add(uint id, uint count, bool bound)
        {
            var template = activityItems!.Get(checked((int)id));
            var core = InventoryRewardGrantService.Create(template, checked((int)count), now);
            if (!core.IsStackable || core.IsExpired(now.ToUnixTimeSeconds()) ||
                bound && template.AttachType.Trim().Trim('`') != "[account]") throw new InvalidDataException("Invalid activity reward template: " + id);
            items.Add(new(0, new(InventoryListType.Main, checked((short)(9 + items.Count))), core));
        }
        Add(reward.PotionID, reward.PotionCount, true);
        if (reward.InvitationCount > 0) Add(reward.InvitationID, reward.InvitationCount, false);
        string key = $"private_activity:{to.Id}:{day}:stage:{reward.ID}";
        // An existing mail without a claim bit is inconsistent. Never credit its wallet again.
        using var exists = ActivitySql(tx, "SELECT 1 FROM mailbox_messages WHERE delivery_key=$key", ("$key", key));
        if (exists.ExecuteScalar() != null) throw new InvalidDataException("Activity receipt mismatch");
        var delivery = new MailboxDelivery(key, to, "系统", $"每日活跃度{reward.Required}点奖励。{reward.HappyTokens}欢乐代币券已计入商城余额。",
            0, items.ToImmutable(), now.ToUnixTimeSeconds());
        var result = DeliverMailInTransaction(tx.Connection!, tx, delivery);
        if (result.Error != MailboxError.None || result.MailId == 0) throw new ActivityException(ActivityStatus.Failed);
    }
}
