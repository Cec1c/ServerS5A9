using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

internal sealed record GmLoginHistoryRow(
    long Id, string Account, string ClientIp, int ChannelId, bool Succeeded, string FailureReason, long CreatedAtUtc);

internal sealed record GmDungeonClearRow(
    long Id, int CharacterId, string Account, string CharacterName, int DungeonId, int MapId,
    int Difficulty, int ClearTimeMs, int FatigueUsed, bool IsParty, bool IsPractice, long ClearedAtUtc);

/// <summary>
/// 95 GM 运营与反作弊轻量遥测表（独立于核心 user_version 迁移编号，使用 CREATE TABLE IF NOT EXISTS）。
/// 包含：登录历史（gm_login_history）、副本通关流水（gm_dungeon_clear_history）、角色副本额度只读汇总与账号契约读取。
/// </summary>
internal sealed class GmTelemetryStore
{
    readonly SqliteGameDatabase database;

    public GmTelemetryStore(string databasePath)
    {
        database = new SqliteGameDatabase(databasePath);
        EnsureSchema();
    }

    public static void EnsureSchema(DbConnection db)
    {
        if (db.IsMariaDb()) return;
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS gm_login_history(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                account TEXT NOT NULL,
                client_ip TEXT NOT NULL,
                channel_id INTEGER NOT NULL DEFAULT 0,
                succeeded INTEGER NOT NULL DEFAULT 1,
                failure_reason TEXT NOT NULL DEFAULT '',
                created_at_utc INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_gm_login_history_account ON gm_login_history(account, created_at_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_gm_login_history_time ON gm_login_history(created_at_utc DESC);

            CREATE TABLE IF NOT EXISTS gm_dungeon_clear_history(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                character_id INTEGER NOT NULL,
                account TEXT NOT NULL,
                character_name TEXT NOT NULL,
                dungeon_id INTEGER NOT NULL,
                map_id INTEGER NOT NULL DEFAULT 0,
                difficulty INTEGER NOT NULL DEFAULT 0,
                clear_time_ms INTEGER NOT NULL DEFAULT 0,
                fatigue_used INTEGER NOT NULL DEFAULT 0,
                is_party INTEGER NOT NULL DEFAULT 0,
                is_practice INTEGER NOT NULL DEFAULT 0,
                cleared_at_utc INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_gm_clear_history_time ON gm_dungeon_clear_history(cleared_at_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_gm_clear_history_account ON gm_dungeon_clear_history(account, cleared_at_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_gm_clear_history_char ON gm_dungeon_clear_history(character_id, cleared_at_utc DESC);
            """;
        cmd.ExecuteNonQuery();
    }

    void EnsureSchema()
    {
        if (database.IsMariaDb) return;
        using var db = database.Open();
        EnsureSchema(db);
    }

    public void RecordLogin(string account, string clientIp, int channelId, bool succeeded, string failureReason)
    {
        try
        {
            using var db = database.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO gm_login_history(account, client_ip, channel_id, succeeded, failure_reason, created_at_utc)
                VALUES($account, $ip, $channel, $ok, $reason, $now)
                """;
            cmd.Parameters.AddWithValue("$account", (account ?? "").Trim().ToLowerInvariant());
            cmd.Parameters.AddWithValue("$ip", clientIp ?? "");
            cmd.Parameters.AddWithValue("$channel", channelId);
            cmd.Parameters.AddWithValue("$ok", succeeded ? 1 : 0);
            cmd.Parameters.AddWithValue("$reason", failureReason ?? "");
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex) when (DbErrors.IsDatabaseException(ex))
        {
            // 遥测写失败不得影响玩家正常登录。
        }
    }

    public static void InsertClearInTransaction(DbConnection db, DbTransaction tx,
        int characterId, string account, string characterName, int dungeonId, int mapId,
        int difficulty, int clearTimeMs, int fatigueUsed, bool isParty, bool isPractice, long clearedAtUtc)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO gm_dungeon_clear_history(character_id, account, character_name, dungeon_id, map_id,
                difficulty, clear_time_ms, fatigue_used, is_party, is_practice, cleared_at_utc)
            VALUES($cid, $account, $name, $dungeon, $map, $diff, $ms, $fatigue, $party, $practice, $now)
            """;
        cmd.Parameters.AddWithValue("$cid", characterId);
        cmd.Parameters.AddWithValue("$account", account);
        cmd.Parameters.AddWithValue("$name", characterName);
        cmd.Parameters.AddWithValue("$dungeon", dungeonId);
        cmd.Parameters.AddWithValue("$map", mapId);
        cmd.Parameters.AddWithValue("$diff", difficulty);
        cmd.Parameters.AddWithValue("$ms", Math.Max(0, clearTimeMs));
        cmd.Parameters.AddWithValue("$fatigue", Math.Max(0, fatigueUsed));
        cmd.Parameters.AddWithValue("$party", isParty ? 1 : 0);
        cmd.Parameters.AddWithValue("$practice", isPractice ? 1 : 0);
        cmd.Parameters.AddWithValue("$now", clearedAtUtc);
        cmd.ExecuteNonQuery();
    }

    public GmLoginHistoryRow[] QueryLoginHistory(string? account, int limit)
    {
        int capped = Math.Clamp(limit, 1, 500);
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        if (!string.IsNullOrWhiteSpace(account))
        {
            cmd.CommandText = """
                SELECT id, account, client_ip, channel_id, succeeded, failure_reason, created_at_utc
                FROM gm_login_history WHERE account=$account ORDER BY created_at_utc DESC, id DESC LIMIT $limit
                """;
            cmd.Parameters.AddWithValue("$account", account.Trim().ToLowerInvariant());
        }
        else
        {
            cmd.CommandText = """
                SELECT id, account, client_ip, channel_id, succeeded, failure_reason, created_at_utc
                FROM gm_login_history ORDER BY created_at_utc DESC, id DESC LIMIT $limit
                """;
        }
        cmd.Parameters.AddWithValue("$limit", capped);
        var list = new List<GmLoginHistoryRow>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new GmLoginHistoryRow(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetInt32(3), reader.GetInt32(4) != 0, reader.GetString(5), reader.GetInt64(6)));
        }
        return [.. list];
    }

    public GmDungeonClearRow[] QueryDungeonClears(string? account, int? characterId, long? fromUtc, long? toUtc, int limit)
    {
        int capped = Math.Clamp(limit, 1, 1000);
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        var where = new List<string>();
        if (!string.IsNullOrWhiteSpace(account))
        {
            where.Add("account=$account");
            cmd.Parameters.AddWithValue("$account", account.Trim().ToLowerInvariant());
        }
        if (characterId is > 0)
        {
            where.Add("character_id=$cid");
            cmd.Parameters.AddWithValue("$cid", characterId.Value);
        }
        if (fromUtc.HasValue)
        {
            where.Add("cleared_at_utc>=$from");
            cmd.Parameters.AddWithValue("$from", fromUtc.Value);
        }
        if (toUtc.HasValue)
        {
            where.Add("cleared_at_utc<=$to");
            cmd.Parameters.AddWithValue("$to", toUtc.Value);
        }
        string clause = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
        cmd.CommandText = $"""
            SELECT id, character_id, account, character_name, dungeon_id, map_id,
                   difficulty, clear_time_ms, fatigue_used, is_party, is_practice, cleared_at_utc
            FROM gm_dungeon_clear_history{clause}
            ORDER BY cleared_at_utc DESC, id DESC LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$limit", capped);
        var list = new List<GmDungeonClearRow>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new GmDungeonClearRow(
                reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt32(4), reader.GetInt32(5), reader.GetInt32(6), reader.GetInt32(7),
                reader.GetInt32(8), reader.GetInt32(9) != 0, reader.GetInt32(10) != 0, reader.GetInt64(11)));
        }
        return [.. list];
    }

    public object ReadAccountContracts(string account)
    {
        string acc = account.Trim().ToLowerInvariant();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var contracts = new Dictionary<int, long>();
        long legacyExpert = 0;
        long walletRevision = 0;
        int goldCardUsed = 0;

        using var db = database.Open();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT revision, premium_contracts FROM account_wallets WHERE account=$account";
            cmd.Parameters.AddWithValue("$account", acc);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                walletRevision = r.GetInt64(0);
                string raw = r.IsDBNull(1) ? "{}" : r.GetString(1);
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(raw);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var prop in doc.RootElement.EnumerateObject())
                            {
                                if (int.TryParse(prop.Name, out int type) && prop.Value.TryGetInt64(out long exp))
                                    contracts[type] = exp;
                            }
                        }
                    }
                    catch (JsonException) { }
                }
            }
        }
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT expires_at FROM account_expert_contracts WHERE account=$account";
            cmd.Parameters.AddWithValue("$account", acc);
            if (cmd.ExecuteScalar() is long val)
                legacyExpert = val;
        }
        // 27 号达人契约取两源最大值
        if (legacyExpert > contracts.GetValueOrDefault(27))
            contracts[27] = legacyExpert;

        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM character_gold_card_uses WHERE account=$account";
            cmd.Parameters.AddWithValue("$account", acc);
            if (cmd.ExecuteScalar() is long cnt) goldCardUsed = (int)cnt;
        }

        int[] knownTypes = [56, 27, 22, 58, 84, 97, 29, 128];
        string LabelOf(int type) => type switch
        {
            56 => "黑钻贵族",
            27 => "达人契约",
            22 => "霸王契约",
            58 => "黄金牌/魔王契约",
            84 => "成长契约",
            97 => "晶体契约",
            29 => "拍卖行优惠券",
            128 => "网吧特权",
            _ => "契约 #" + type
        };

        var items = knownTypes.Select(t =>
        {
            long exp = contracts.GetValueOrDefault(t);
            return new
            {
                type = t,
                label = LabelOf(t),
                expiresAt = exp > 0 ? exp : 0,
                active = exp > now,
                remainingSeconds = exp > now ? exp - now : 0
            };
        }).ToArray();

        return new
        {
            account = acc,
            walletRevision,
            goldCardUsed,
            nowUtc = now,
            contracts = items
        };
    }

    public object? ReadCharacterDungeonQuotas(string account, string characterName)
    {
        string acc = account.Trim().ToLowerInvariant();
        using var db = database.Open();
        int charId = 0, level = 0;
        long revision = 0;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT id, level, revision FROM characters WHERE account=$account AND lower(name)=lower($name)";
            cmd.Parameters.AddWithValue("$account", acc);
            cmd.Parameters.AddWithValue("$name", characterName);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            charId = r.GetInt32(0);
            level = r.GetInt32(1);
            revision = r.GetInt64(2);
        }

        var quotas = new List<object>();

        // 1. 疲劳与疲劳蓄电池
        int fatigueUsed = 0, fatigueMax = 156;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT used, maximum FROM character_fatigue WHERE character_id=$cid";
            cmd.Parameters.AddWithValue("$cid", charId);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { fatigueUsed = r.GetInt32(0); fatigueMax = r.GetInt32(1); }
        }
        int batteryValue = 0;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT charging FROM character_fatigue_battery WHERE character_id=$cid";
            cmd.Parameters.AddWithValue("$cid", charId);
            if (cmd.ExecuteScalar() is long bv) batteryValue = (int)bv;
        }
        quotas.Add(new
        {
            key = "fatigue_battery",
            name = "疲劳蓄电池（充能）",
            category = "daily",
            resetSchedule = "每日 06:00 刷新",
            used = fatigueUsed,
            limit = fatigueMax,
            canReset = true,
            detail = $"当前疲劳已用 {fatigueUsed}/{fatigueMax}，蓄电池充能 {batteryValue}"
        });

        // 2. 每日专项副本（强袭模式 / 黎明裂缝 / 每日入场）
        int assaultUsed = 0;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT clear_count FROM character_assault_daily WHERE character_id=$cid";
            cmd.Parameters.AddWithValue("$cid", charId);
            if (cmd.ExecuteScalar() is long v) assaultUsed = (int)v;
        }
        quotas.Add(new
        {
            key = "dungeon_limit",
            name = "强袭模式 / 每日副本次数",
            category = "daily",
            resetSchedule = "每日 06:00 刷新",
            used = assaultUsed,
            limit = 4,
            canReset = true,
            detail = "重置该账号/角色的每日副本与专项入场计数"
        });

        int crackUsed = 0;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT clear_count FROM character_crack_daily WHERE character_id=$cid";
            cmd.Parameters.AddWithValue("$cid", charId);
            if (cmd.ExecuteScalar() is long v) crackUsed = (int)v;
        }
        quotas.Add(new
        {
            key = "crack_daily",
            name = "黎明裂缝 / 魔界裂缝",
            category = "daily",
            resetSchedule = "每日 06:00 刷新",
            used = crackUsed,
            limit = 3,
            canReset = true,
            detail = "重置每日黎明裂缝与特殊副本入场计数"
        });

        // 3. 角色按副本入场记录（character_dungeon_incount）
        int totalDailyIncount = 0, totalWeeklyIncount = 0;
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT COALESCE(SUM(daily_used), 0), COALESCE(SUM(weekly_used), 0) FROM character_dungeon_incount WHERE character_id=$cid";
            cmd.Parameters.AddWithValue("$cid", charId);
            using var r = cmd.ExecuteReader();
            if (r.Read()) { totalDailyIncount = r.GetInt32(0); totalWeeklyIncount = r.GetInt32(1); }
        }
        quotas.Add(new
        {
            key = "reward_limit",
            name = "每日/每周奖励次数上限",
            category = "daily",
            resetSchedule = "每日/每周 06:00 刷新",
            used = totalDailyIncount,
            limit = Math.Max(totalDailyIncount, 10),
            canReset = true,
            detail = "重置账号及角色的奖励领取上限与副本次数"
        });

        // 4. 每周团本与周常（0=安徒恩, 1=卢克, 2=超时空漩涡, 3=普雷）
        var raidCounts = new Dictionary<int, int>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT raid_type, COUNT(*) FROM character_raid_runs WHERE character_id=$cid GROUP BY raid_type";
            cmd.Parameters.AddWithValue("$cid", charId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                raidCounts[r.GetInt32(0)] = r.GetInt32(1);
        }
        (int RaidType, string Key, string Name, int WeeklyLimit)[] raids =
        [
            (0, "anton", "安徒恩攻坚战", 2),
            (1, "luke", "卢克攻坚战", 2),
            (2, "fiend_war", "超时空漩涡攻坚战", 2),
            (3, "prey", "普雷·伊希斯攻坚战", 2)
        ];
        foreach (var raid in raids)
        {
            int used = raidCounts.GetValueOrDefault(raid.RaidType);
            quotas.Add(new
            {
                key = "weekly_entry:" + raid.Key,
                name = raid.Name,
                category = "weekly",
                resetSchedule = "每周六/周四 06:00 刷新",
                used,
                limit = raid.WeeklyLimit,
                canReset = true,
                detail = "执行周常与攻坚战入场次数重置（影响该账号当前周期）"
            });
        }

        // 5. 泰波尔斯 / 周常总入口
        quotas.Add(new
        {
            key = "weekly_entry",
            name = "泰波尔斯 / 全部周常入场",
            category = "weekly",
            resetSchedule = "每周四 06:00 刷新",
            used = totalWeeklyIncount + raidCounts.Values.Sum(),
            limit = 6,
            canReset = true,
            detail = "一键重置全部周常副本（鸟背/超时空/普雷/安徒恩/卢克）入场次数"
        });

        return new
        {
            accountId = acc,
            characterId = charId,
            characterName,
            characterLevel = level,
            revision,
            quotas
        };
    }
}
