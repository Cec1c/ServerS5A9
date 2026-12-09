using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using DfoServer.Game.Woodpecker;
using Microsoft.Data.Sqlite;
using static DfoServer.Game.Woodpecker.WoodpeckerRules;

namespace DfoServer.Persistence;

internal sealed partial class WoodpeckerStore : IWoodpeckerStore
{
    readonly SqliteGameDatabase database;
    readonly Func<byte,byte,string> profession;
    // 在同一只读快照内批量或索引读取目标服已有名望。原版 95 无此数值。
    readonly Func<DbConnection,DbTransaction,ushort,long?>? fame;
    public WoodpeckerStore(string path, Func<byte,byte,string> profession,
        Func<DbConnection,DbTransaction,ushort,long?>? fame = null)
    {
        this.profession = profession;
        this.fame = fame;
        database = new(path);
        if (database.IsMariaDb) return;
        using var db = database.Open();
        using var write = db.BeginWrite("WoodpeckerStore.Schema");
        using var tx = write.Transaction;
        using var cmd = Command(db, tx, """
            CREATE TABLE IF NOT EXISTS woodpecker_clears(
                character_id INTEGER NOT NULL, hash TEXT NOT NULL, account TEXT NOT NULL, name TEXT NOT NULL,
                job INTEGER NOT NULL, grow_type INTEGER NOT NULL, level INTEGER NOT NULL,
                dungeon_id INTEGER NOT NULL, dungeon_name TEXT NOT NULL, difficulty INTEGER NOT NULL,
                started INTEGER NOT NULL, finished INTEGER NOT NULL CHECK(finished>=started), fatigue INTEGER,
                PRIMARY KEY(character_id,hash));
            CREATE INDEX IF NOT EXISTS wp_clear_window ON woodpecker_clears(finished);
            CREATE INDEX IF NOT EXISTS wp_clear_day ON woodpecker_clears(character_id,dungeon_id,finished);
            CREATE TABLE IF NOT EXISTS woodpecker_queries(character_id INTEGER NOT NULL, queried INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS wp_quota ON woodpecker_queries(character_id,queried);
            CREATE TABLE IF NOT EXISTS woodpecker_reports(
                id INTEGER PRIMARY KEY AUTOINCREMENT, reporter INTEGER NOT NULL, suspect INTEGER NOT NULL, hash TEXT NOT NULL,
                snapshot TEXT NOT NULL CHECK(json_valid(snapshot)), created INTEGER NOT NULL,
                status TEXT NOT NULL CHECK(status IN ('pending','confirmed','rewarded','dismissed')),
                review_note TEXT NOT NULL DEFAULT '', reviewed_by TEXT NOT NULL DEFAULT '', reviewed INTEGER);
            CREATE UNIQUE INDEX IF NOT EXISTS wp_pending ON woodpecker_reports(reporter,suspect,hash) WHERE status='pending';
            CREATE INDEX IF NOT EXISTS wp_history_idx ON woodpecker_reports(reporter,created DESC,id DESC);
            CREATE INDEX IF NOT EXISTS wp_by_status ON woodpecker_reports(status,created DESC,id DESC);
            CREATE TABLE IF NOT EXISTS woodpecker_reviews(
                id INTEGER PRIMARY KEY, report_id INTEGER NOT NULL REFERENCES woodpecker_reports(id),
                reviewed INTEGER NOT NULL, reviewer TEXT NOT NULL, status TEXT NOT NULL, note TEXT NOT NULL);
            """);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    static DbCommand Command(DbConnection db, DbTransaction tx, string sql, params (string,object?)[] args)
    {
        var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (key,value) in args) cmd.Parameters.AddWithValue("$"+key,value ?? DBNull.Value);
        return cmd;
    }

    // 紧跟正式结算回执 INSERT，复用同一事务。角色、归属和副本编号取自真实回执。
    internal static string RecordClear(DbConnection db, DbTransaction tx, ushort characterId, Guid eventId,
        string dungeon, int difficulty, DateTimeOffset started, DateTimeOffset finished, long? fatigue)
    {
        string ev = eventId.ToString("N");
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"S5A9/woodpecker/{Id(characterId)}/{ev}")));
        using var cmd = Command(db,tx,"""
            INSERT INTO woodpecker_clears(character_id,hash,account,name,job,grow_type,level,dungeon_id,dungeon_name,difficulty,started,finished,fatigue)
            SELECT s.character_id,$hash,s.account,c.name,c.job,c.grow_type,s.after_level,s.dungeon_id,$name,$diff,$start,$end,$fatigue
            FROM character_dungeon_settlement_receipts s JOIN characters c ON c.id=s.character_id AND c.account=s.account
            WHERE s.character_id=$id AND s.event_id=$ev
            ON CONFLICT(character_id,hash) DO NOTHING
            """,("id",characterId),("ev",ev),("hash",hash),("name",dungeon),("diff",difficulty),
            ("start",started.ToUnixTimeMilliseconds()),("end",finished.ToUnixTimeMilliseconds()),("fatigue",fatigue));
        if (cmd.ExecuteNonQuery()==0)
        {
            using var existing=Command(db,tx,"SELECT 1 FROM woodpecker_clears WHERE character_id=$id AND hash=$hash",("id",characterId),("hash",hash));
            if (existing.ExecuteScalar() is null) throw new InvalidDataException("缺少已提交的通关事实");
        }
        return hash;
    }

    static (string Name,uint Gold) Verify(DbConnection db,DbTransaction tx,WoodpeckerPlayer p)
    {
        using var cmd=Command(db,tx,"""
            SELECT c.name,c.gold FROM characters c JOIN accounts a ON a.account_id=c.account
            WHERE c.id=$id AND c.account=$account AND a.disabled=0 AND a.revision=$revision
            """,("id",p.Id),("account",p.Account),("revision",p.AuthRevision));
        using var r=cmd.ExecuteReader();
        if (!r.Read()) throw WoodpeckerError.Login();
        return (r.GetString(0),checked((uint)r.GetInt64(1)));
    }

    static WoodpeckerQuota Quota(DbConnection db,DbTransaction tx,ushort id,DateTimeOffset now)
    {
        using var cmd=Command(db,tx,"SELECT count(*),min(queried) FROM woodpecker_queries WHERE character_id=$id AND queried>$start",
            ("id",id),("start",now.AddHours(-1).ToUnixTimeMilliseconds()));
        using var r=cmd.ExecuteReader();
        r.Read();
        DateTimeOffset? reset = r.IsDBNull(1) ? null : DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(1)).AddHours(1).ToOffset(ChinaOffset);
        return new(r.GetInt32(0),reset,reset.HasValue ? Math.Max(0,(long)(reset.Value-now).TotalSeconds) : 0);
    }

    public void Authorize(WoodpeckerPlayer p)
    {
        using var db=database.Open();
        using var tx=db.BeginRead();
        Verify(db,tx,p);
    }

    public object Meta(WoodpeckerPlayer p, DateTimeOffset now)
    {
        using var db=database.Open();
        using var tx=db.BeginRead();
        var (name,gold)=Verify(db,tx,p);
        using var cmd=Command(db,tx,ReportColumns+" WHERE reporter=$id ORDER BY (status='pending') DESC,created DESC,id DESC LIMIT 20",("id",p.Id));
        return new { accountId=p.Account, characterId=Id(p.Id), characterName=name, gold, reportGoldFee=Fee,
            rewardNotice="核实作弊后，由管理员发放奖励", quota=Quota(db,tx,p.Id,now), myReports=Reports(cmd) };
    }

    static DateTimeOffset Midnight(DateTimeOffset stamp) => new(stamp.ToOffset(ChinaOffset).Date,ChinaOffset);

    public object Clears(WoodpeckerPlayer p,string dungeon,string sort,string range,DateTimeOffset now)
    {
        using var db=database.Open();
        WoodpeckerQuota quota;
        using (var write=db.BeginWrite("WoodpeckerStore.Quota"))
        using (var tx=write.Transaction)
        {
            Verify(db,tx,p);
            quota=Quota(db,tx,p.Id,now);
            if (quota.Remaining==0) throw new WoodpeckerError(429,"本角色每小时仅限查询 5 次",new { quota });
            using var cmd=Command(db,tx,"""
                DELETE FROM woodpecker_queries WHERE character_id=$id AND queried<=$cutoff;
                INSERT INTO woodpecker_queries(character_id,queried) VALUES($id,$now)
                """,("id",p.Id),("cutoff",now.AddHours(-1).ToUnixTimeMilliseconds()),("now",now.ToUnixTimeMilliseconds()));
            cmd.ExecuteNonQuery();
            quota=Quota(db,tx,p.Id,now);
            tx.Commit();
        }
        var midnight=Midnight(now);
        range=range=="7d" ? "7d" : "today";
        sort=sort=="daily_count" ? sort : "speed";
        string order=(sort=="daily_count" ? "daily DESC," : "")+"(finished=started),finished-started,finished DESC,hash";
        dungeon=Trim(dungeon,60);
        using var read=db.BeginRead();
        var (_,gold)=Verify(db,read,p);
        using var query=Command(db,read,"SELECT "+ClearColumns+"""
            ,count(*) OVER(PARTITION BY h.character_id,h.dungeon_id,(h.finished+28800000)/86400000) AS daily
            """+ClearFrom+" WHERE finished >= $from AND finished < $to AND instr(lower(dungeon_name),lower($search))>0 ORDER BY "+order+" LIMIT 50",
            ("me",p.Id),("from",midnight.AddDays(range=="7d" ? -6 : 0).ToUnixTimeMilliseconds()),
            ("to",midnight.AddDays(1).ToUnixTimeMilliseconds()),("search",dungeon));
        var records=new List<WoodpeckerClear>();
        using var r=query.ExecuteReader();
        while (r.Read()) records.Add(Clear(r,p.Id));
        r.Close();
        if (fame != null)
        {
            var values=new Dictionary<string,long?>();
            for(int i=0;i<records.Count;i++)
            {
                var rec=records[i];
                if (!values.TryGetValue(rec.CharacterId,out var value))
                    values[rec.CharacterId]=value=fame(db,read,ushort.Parse(rec.CharacterId,CultureInfo.InvariantCulture));
                records[i]=rec with { Fame=value };
            }
        }
        return new { records, quota, gold, sort, range, dungeon };
    }

    const string ClearColumns = """
        h.hash,h.account,h.character_id,h.name,h.dungeon_name,h.dungeon_id,h.difficulty,h.started,h.finished,h.fatigue,
        coalesce(c.job,h.job),coalesce(c.grow_type,h.grow_type),coalesce(c.level,h.level),
        exists(SELECT 1 FROM woodpecker_reports w WHERE w.reporter=$me AND w.suspect=h.character_id AND w.hash=h.hash)
        """;
    const string ClearFrom=" FROM woodpecker_clears h LEFT JOIN characters c ON c.id=h.character_id AND c.account=h.account";
    WoodpeckerClear Clear(DbDataReader r,ushort me) => new(r.GetString(0),r.GetString(1),Id(r.GetInt32(2)),
        r.GetString(3),r.GetString(4),r.GetInt32(5),r.GetInt32(6),Stamp(r,7),Stamp(r,8),
        r.IsDBNull(9)?null:r.GetInt64(9),r.GetInt32(14),null,profession(r.GetByte(10),r.GetByte(11)),r.GetInt32(12),
        r.GetInt32(2)==me,r.GetBoolean(13));
    static DateTimeOffset Stamp(DbDataReader r,int column) => DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(column));
}
