using System.Data.Common;
using DfoServer.Persistence;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace DfoServer.Xiaoyue;

public sealed record StatsRole(long Id, string Name, bool Deleted, long[] Values);
public sealed record StatsPeriod(string Key, string Label, string From, string Through, long[] Totals, StatsRole[] Roles);
public sealed record StatsSnapshot(string Account, long CharacterId, string Name, string Adventure,
    DateTimeOffset UpdatedAt, StatsPeriod[] Periods);

public static class XiaoyueStore
{
    // PSA4 order. Gold total (7) and epic sources (13..16) are derived.
    static readonly string[] MetricNames = ["fatigue_spent", "abyss_completed", "epic_pickup", "unique_pickup",
        "legendary_pickup", "adventure_recommended_dungeon_clears", "colorless_spent", "gold_spent",
        "gold_reinforce_spent", "gold_amplify_spent", "gold_forge_spent", "gold_repair_spent", "gold_enchant_spent"];
    static readonly TimeSpan GameOffset = TimeSpan.FromHours(8);
    public static DateOnly ServiceDay(DateTimeOffset at) =>
        DateOnly.FromDateTime(at.ToOffset(GameOffset).AddHours(-6).DateTime);
    static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static void Install(DbConnection db)
    {
        if (db.IsMariaDb()) return;
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS xiaoyue_activity_events(
              account TEXT NOT NULL, character_id INTEGER NOT NULL CHECK(character_id>0),
              event_id TEXT NOT NULL CHECK(length(event_id) BETWEEN 1 AND 128),
              metric TEXT NOT NULL CHECK(metric IN ('fatigue_spent','abyss_completed','epic_pickup','unique_pickup',
                'legendary_pickup','adventure_recommended_dungeon_clears','colorless_spent','gold_reinforce_spent',
                'gold_amplify_spent','gold_forge_spent','gold_repair_spent','gold_enchant_spent')),
              amount INTEGER NOT NULL CHECK(amount>0), dungeon_id INTEGER NOT NULL CHECK(dungeon_id>=0),
              service_day TEXT NOT NULL, occurred_at INTEGER NOT NULL,
              PRIMARY KEY(account,character_id,event_id,metric)
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS xiaoyue_account_day ON xiaoyue_activity_events(account,service_day,character_id);
            CREATE INDEX IF NOT EXISTS xiaoyue_metric_day ON xiaoyue_activity_events(metric,service_day,account,character_id);
            """;
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    // Join the caller's successful asset transaction. A replay keeps its original service day.
    public static void Record(DbConnection db, DbTransaction tx, string account, long characterId,
        string eventId, string metric, long amount, long dungeonId, DateTimeOffset occurred)
    {
        if (tx.Connection != db || string.IsNullOrWhiteSpace(account) || characterId < 1 ||
            string.IsNullOrWhiteSpace(eventId) || eventId.Length > 128 || dungeonId < 0 || amount <= 0 ||
            Array.IndexOf(MetricNames, metric) is -1 or 7) throw new InvalidDataException("Invalid activity event");
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$a",account);
        cmd.Parameters.AddWithValue("$c",characterId);
        cmd.Parameters.AddWithValue("$e",eventId);
        cmd.Parameters.AddWithValue("$m",metric);
        cmd.Parameters.AddWithValue("$n",amount);
        cmd.Parameters.AddWithValue("$d",dungeonId);
        cmd.Parameters.AddWithValue("$day",Day(ServiceDay(occurred)));
        cmd.Parameters.AddWithValue("$at",occurred.ToUnixTimeSeconds());
        cmd.CommandText = "SELECT 1 FROM characters WHERE account=$a AND id=$c";
        if (cmd.ExecuteScalar() is null) throw new InvalidDataException("Activity owner changed");
        cmd.CommandText = """
            INSERT INTO xiaoyue_activity_events(account,character_id,event_id,metric,amount,dungeon_id,service_day,occurred_at)
            VALUES($a,$c,$e,$m,$n,$d,$day,$at) ON CONFLICT(account,character_id,event_id,metric) DO NOTHING
            """;
        if (cmd.ExecuteNonQuery() == 1) return;
        cmd.CommandText = """
            SELECT 1 FROM xiaoyue_activity_events WHERE account=$a AND character_id=$c AND event_id=$e
            AND metric=$m AND amount=$n AND dungeon_id=$d
            """;
        if (cmd.ExecuteScalar() is null) throw new InvalidDataException("Conflicting activity receipt");
    }

    public static StatsSnapshot Read(DbConnection db,string account,long characterId,DateTimeOffset at)
    {
        using var tx = db.BeginRead();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$a",account);
        cmd.CommandText = """
            SELECT c.id,c.name,coalesce(d.recommended_dungeon_clears,0)
            FROM characters c LEFT JOIN character_dungeon_state d ON d.character_id=c.id AND d.account=c.account
            WHERE c.account=$a ORDER BY c.id
            """;
        var roster = new Dictionary<long,(string Name,long Clears)>();
        using (var reader=cmd.ExecuteReader())
            while(reader.Read()) roster.Add(reader.GetInt64(0),(reader.GetString(1),reader.GetInt64(2)));
        if (!roster.TryGetValue(characterId,out var current)) throw new InvalidDataException("Selected character changed");
        cmd.CommandText = "SELECT name FROM account_adventures WHERE account=$a AND name_initialized=1";
        string? adventure = cmd.ExecuteScalar() as string;
        var today = ServiceDay(at);
        var monday = today.AddDays(-(((int)today.DayOfWeek+6)%7));
        var periods = new[]{("today","今日",Day(today),Day(today)),("week","本周",Day(monday),Day(monday.AddDays(6))),
            ("all","累计","","")};
        var results = new List<StatsPeriod>(3);
        foreach (var (key,label,from,through) in periods)
        {
            bool lifetime = key=="all";
            var roles = roster.ToDictionary(p=>p.Key,p=>new StatsRole(p.Key,p.Value.Name,false,new long[17]));
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$a",account);
            cmd.CommandText = """
                SELECT character_id,metric,
                  CASE WHEN metric<>'epic_pickup' THEN -1 WHEN dungeon_id IN (6062,6063,6064,6065) THEN 13
                       WHEN dungeon_id=316 THEN 14 WHEN dungeon_id=7539 THEN 15 ELSE 16 END AS source,
                  sum(amount) FROM xiaoyue_activity_events WHERE account=$a
                """;
            if (!lifetime)
            {
                cmd.CommandText += " AND service_day BETWEEN $from AND $through";
                cmd.Parameters.AddWithValue("$from",from);
                cmd.Parameters.AddWithValue("$through",through);
            }
            cmd.CommandText += " GROUP BY character_id,metric,source";
            using (var reader=cmd.ExecuteReader())
                while(reader.Read())
                {
                    long id=reader.GetInt64(0);
                    if (!roles.TryGetValue(id,out var row))
                        roles.Add(id,row=new StatsRole(id,"历史角色 "+id.ToString(CultureInfo.InvariantCulture),true,new long[17]));
                    int i=Array.IndexOf(MetricNames,reader.GetString(1));
                    long amount=reader.GetInt64(3);
                    if (i<0 || i==7 || amount<0) throw new InvalidDataException("Invalid activity total");
                    checked
                    {
                        row.Values[i]+=amount;
                        if (i==2) row.Values[reader.GetInt32(2)]+=amount;
                        if (i>=8) row.Values[7]+=amount;
                    }
                }
            var totals = new long[17];
            foreach(var row in roles.Values)
            {
                if(lifetime) row.Values[5]=roster.TryGetValue(row.Id,out var live)? live.Clears : 0;
                for(int i=0;i<totals.Length;i++) totals[i]=checked(totals[i]+row.Values[i]);
            }
            results.Add(new(key,label,from,through,totals,roles.Values.OrderBy(r=>r.Deleted).ThenBy(r=>r.Id).ToArray()));
        }
        tx.Commit();
        return new(account,characterId,current.Name,string.IsNullOrWhiteSpace(adventure)?"未命名冒险团":adventure,
            at.ToOffset(GameOffset),results.ToArray());
    }
}
