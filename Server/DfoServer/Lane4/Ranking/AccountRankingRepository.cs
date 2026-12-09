using System.Data.Common;
using DfoServer.Persistence;
using System.Buffers.Binary;
using System.Text;
using DfoServer.Game.Ranking;
using Microsoft.Data.Sqlite;
using static DfoServer.Game.Ranking.AccountRanking;

namespace DfoServer.Persistence.Ranking;

internal static class AccountRankingRepository
{
    internal static byte[] Read(DbConnection db, string account, RankRequest r, DateTimeOffset now, CancellationToken stop = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        stop.ThrowIfCancellationRequested();
        var (from, through) = Window(r.Period, now);
        using var command = db.CreateCommand();
        command.CommandTimeout = 3;
        using var interruption = db.RegisterInterrupt(stop, command);
        string contributions = r.Metric == 2 && r.Period == 2
            ? """
              SELECT s.account, s.character_id, s.recommended_dungeon_clears AS score
              FROM character_dungeon_state s JOIN characters c ON c.id=s.character_id AND c.account=s.account
              WHERE s.recommended_dungeon_clears>0
              """
            : RankingLedger.Contributions(command, r.Metric, from, through);
        string binaryCollation = db.IsMariaDb() ? "COLLATE utf8mb4_bin" : "COLLATE BINARY";
        string pageStartExpr = db.IsMariaDb()
            ? "LEAST($offset, FLOOR(GREATEST(count(*)-1,0)/5)*5)"
            : "min($offset, max(count(*)-1,0)/5*5)";
        string listing = r.Mode == 0
            ? "SELECT pos, `rank`, n, score, account, character_id FROM board"
            : """
              SELECT row_number() OVER (ORDER BY score DESC, CAST(character_id AS TEXT)) AS pos,
                     row_number() OVER (ORDER BY score DESC, CAST(character_id AS TEXT)) AS `rank`,
                     1 AS n, score, account, character_id FROM raw WHERE account=$self
              """;
        command.CommandText = $$"""
            WITH raw AS ({{contributions}}),
            grouped AS (
              SELECT *, sum(score) OVER(PARTITION BY account) AS total,
                     count(*) OVER(PARTITION BY account) AS n,
                     row_number() OVER(PARTITION BY account ORDER BY score DESC,CAST(character_id AS TEXT)) AS contribution
              FROM raw),
            board AS (
              SELECT row_number() OVER(ORDER BY total DESC, account {{binaryCollation}}) AS pos,
                     rank() OVER(ORDER BY total DESC) AS `rank`, n,total AS score,account,character_id
              FROM grouped WHERE contribution=1),
            listing AS ({{listing}}),
            bounds AS (SELECT count(*) AS total, {{pageStartExpr}} AS start FROM listing),
            page AS (SELECT l.* FROM listing l,bounds WHERE l.pos>bounds.start AND l.pos<=bounds.start+5)
            SELECT bounds.total,bounds.start,coalesce(me.`rank`,0),coalesce(me.score,0),coalesce(me.n,0),
                   coalesce(my_adv.name,''),page.`rank`,page.n,page.score,coalesce(c.name,''),coalesce(a.name,'')
            FROM bounds LEFT JOIN board me ON me.account=$self
            LEFT JOIN account_adventures my_adv ON my_adv.account=$self AND my_adv.name_initialized=1
            LEFT JOIN page ON 1=1 LEFT JOIN characters c ON c.id=page.character_id AND c.account=page.account
            LEFT JOIN account_adventures a ON a.account=page.account AND a.name_initialized=1
            ORDER BY page.pos
            """;
        command.Parameters.AddWithValue("$self", account);
        command.Parameters.AddWithValue("$offset", r.Offset);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new InvalidDataException("缺少排行榜元数据");
        int header = r.Named ? 128 : 64, stride = r.Named ? 144 : 80;
        var data = new byte[header + 5 * stride];
        (r.Named ? "RKA2"u8 : "RKA1"u8).CopyTo(data);
        data[4] = r.Metric;
        data[5] = r.Period;
        data[6] = r.Mode;
        Put32(data, 8, reader.GetInt64(0));
        Put32(data, 12, reader.GetInt64(1));
        Put32(data, 16, reader.GetInt64(2));
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(20), reader.GetInt64(3));
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(28), now.ToUnixTimeSeconds());
        Encoding.ASCII.GetBytes(from, data.AsSpan(36, 10));
        Encoding.ASCII.GetBytes(through, data.AsSpan(46, 10));
        Put32(data, 56, reader.GetInt64(4));
        if (r.Named) WriteRankName(data.AsSpan(64,64), reader.GetString(5), "未命名冒险团");
        int count = 0;
        do
        {
            if (reader.IsDBNull(6)) break;
            var row = data.AsSpan(header + stride * count++, stride);
            Put32(row, 0, reader.GetInt64(6));
            Put32(row, 4, reader.GetInt64(7));
            BinaryPrimitives.WriteInt64LittleEndian(row[8..], reader.GetInt64(8));
            WriteRankName(row.Slice(16,64), reader.GetString(9), "历史角色");
            if (r.Named) WriteRankName(row.Slice(80,64), reader.GetString(10), "未命名冒险团");
        } while (reader.Read());
        data[7] = checked((byte)count);
        int length = header + stride * count;
        var output = Envelope(r,0,length);
        data.AsSpan(0,length).CopyTo(output.AsSpan(20));
        stop.ThrowIfCancellationRequested();
        return output;
    }
}
