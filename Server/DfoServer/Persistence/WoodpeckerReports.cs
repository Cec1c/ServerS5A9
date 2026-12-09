using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using DfoServer.Game.Woodpecker;
using Microsoft.Data.Sqlite;
using static DfoServer.Game.Woodpecker.WoodpeckerRules;

namespace DfoServer.Persistence;

internal sealed partial class WoodpeckerStore
{
    const string ReportColumns="SELECT id,snapshot,created,status,review_note,reviewed_by,reviewed FROM woodpecker_reports";

    static JsonObject ReportRow(DbDataReader r)
    {
        var obj=JsonNode.Parse(r.GetString(1))!.AsObject();
        obj["id"]=r.GetInt64(0);
        obj["idExact"]=Id(r.GetInt64(0));
        obj["createdAt"]=Stamp(r,2);
        obj["status"]=r.GetString(3);
        obj["reviewNote"]=r.GetString(4);
        obj["reviewedBy"]=r.GetString(5);
        obj["reviewedAt"]=r.IsDBNull(6) ? null : Stamp(r,6);
        return obj;
    }

    static List<JsonObject> Reports(DbCommand cmd)
    {
        using var r=cmd.ExecuteReader();
        var reports=new List<JsonObject>();
        while(r.Read()) reports.Add(ReportRow(r));
        return reports;
    }

    public WoodpeckerReportResult Report(WoodpeckerPlayer p,long revision,uint gold,ushort suspect,string hash,string reason,DateTimeOffset now)
    {
        if (suspect==p.Id) throw new WoodpeckerError(400,"不能举报自己的通关记录");
        if (suspect==0 || hash.Length!=64 || !hash.All(char.IsAsciiHexDigit))
            throw new WoodpeckerError(400,"请指定有效的通关记录");
        hash=hash.ToUpperInvariant();
        using var db=database.Open();
        using var write=db.BeginWrite("WoodpeckerStore.Report");
        using var tx=write.Transaction;
        var (name,balance)=Verify(db,tx,p);
        using var pending=Command(db,tx,"SELECT 1 FROM woodpecker_reports WHERE reporter=$me AND suspect=$id AND hash=$hash AND status='pending'",
            ("me",p.Id),("id",suspect),("hash",hash));
        if (pending.ExecuteScalar()!=null) throw new WoodpeckerError(409,"该条举报正在等待复审");
        using var lookup=Command(db,tx,"SELECT "+ClearColumns+"""
            ,(SELECT count(*) FROM woodpecker_clears d WHERE d.character_id=h.character_id AND d.dungeon_id=h.dungeon_id
              AND d.finished>=((h.finished+28800000)/86400000)*86400000-28800000
              AND d.finished<((h.finished+28800000)/86400000+1)*86400000-28800000)
            """+ClearFrom+" WHERE h.character_id=$id AND h.hash=$hash",("me",p.Id),("id",suspect),("hash",hash));
        WoodpeckerClear row;
        using(var r=lookup.ExecuteReader())
        {
            if (!r.Read()) throw new WoodpeckerError(404,"未找到该条通关记录");
            row=Clear(r,p.Id);
        }
        if (balance!=gold) throw new WoodpeckerError(409,"金币余额已变化，请刷新");
        if (gold<Fee) throw new WoodpeckerError(400,"当前角色金币不足 100 万");
        using var deduct=Command(db,tx,"""
            UPDATE characters SET gold=gold-$fee,revision=revision+1
            WHERE id=$id AND account=$account AND revision=$revision AND gold=$before AND gold>=$fee
            """,("id",p.Id),("account",p.Account),("revision",revision),("before",gold),("fee",Fee));
        if (deduct.ExecuteNonQuery()!=1) throw new WoodpeckerError(409,"角色状态已变化，请刷新");
        using var audit=Command(db,tx,"""
            INSERT INTO currency_audit_log(account,character_id,generation,action_name,currency_kind,account_scope,balance_before,balance_after)
            VALUES($account,$id,$gen,'woodpecker_report_fee',0,0,$before,$after)
            """,("account",p.Account),("id",p.Id),("gen",p.Generation),("before",gold),("after",gold-Fee));
        audit.ExecuteNonQuery();
        var snapshot=new {
            reporterAccountId=p.Account, reporterAccountName=p.Account, reporterCharacterId=Id(p.Id), reporterCharacterName=name,
            suspectAccountId=row.AccountId,suspectCharacterId=row.CharacterId,suspectCharacterName=row.CharacterName,
            suspectFame=fame?.Invoke(db,tx,suspect),suspectProfession=row.Profession,suspectLevel=row.Level,
            completionHash=hash,dungeonId=row.DungeonId,dungeonName=row.DungeonName,difficulty=row.Difficulty,
            durationMs=row.DurationMs,dailyClearCount=row.DailyClearCount,fatigueSpent=row.FatigueSpent,
            startedAt=row.StartedAt,finishedAt=row.FinishedAt,reason=Trim(reason,300),goldFee=Fee
        };
        using var insert=Command(db,tx,"""
            INSERT INTO woodpecker_reports(reporter,suspect,hash,snapshot,created,status)
            VALUES($me,$id,$hash,$snapshot,$created,'pending') RETURNING id
            """,("me",p.Id),("id",suspect),("hash",hash),("snapshot",JsonSerializer.Serialize(snapshot)),("created",now.ToUnixTimeMilliseconds()));
        long id=(long)insert.ExecuteScalar()!;
        var result=ReadReport(db,tx,id);
        tx.Commit();
        return new(result,gold-Fee);
    }

    static JsonObject ReadReport(DbConnection db,DbTransaction tx,long id)
    {
        using var cmd=Command(db,tx,ReportColumns+" WHERE id=$id",("id",id));
        using var r=cmd.ExecuteReader();
        if (!r.Read()) throw new WoodpeckerError(404,"未找到该举报");
        return ReportRow(r);
    }

    public WoodpeckerPage List(string status,string search,int limit,int offset)
    {
        if (status!="all" && !Status(status) || limit is <1 or >200 || offset<0 || search.Contains('\0'))
            throw new WoodpeckerError(400,"筛选或分页参数无效");
        using var db=database.Open();
        using var tx=db.BeginRead();
        string where="";
        if (search.Length>0)
        {
            string[] fields=["reporterAccountId","reporterCharacterName","suspectAccountId","suspectCharacterName","dungeonName"];
            where=" WHERE ("+string.Join(" OR ",fields.Select(f=>$"instr(lower(json_extract(snapshot,'$.{f}')),lower($q))>0"))+
                " OR instr(reporter,$q)>0 OR instr(suspect,$q)>0 OR instr(hash,upper($q))>0)";
        }
        using var group=Command(db,tx,"SELECT status,count(*) FROM woodpecker_reports"+where+" GROUP BY status");
        if(search.Length>0) group.Parameters.AddWithValue("$q",search);
        var counts=new Dictionary<string,long> { ["all"]=0,["pending"]=0,["confirmed"]=0,["rewarded"]=0,["dismissed"]=0 };
        using(var r=group.ExecuteReader())
            while(r.Read()) { counts[r.GetString(0)]=r.GetInt64(1); counts["all"]+=r.GetInt64(1); }
        if (status!="all") where+=(where.Length==0 ? " WHERE " : " AND ")+"status=$status";
        using var list=Command(db,tx,ReportColumns+where+" ORDER BY created DESC,id DESC LIMIT $n OFFSET $skip",("n",limit),("skip",offset));
        if(search.Length>0) list.Parameters.AddWithValue("$q",search);
        if(status!="all") list.Parameters.AddWithValue("$status",status);
        var reports=Reports(list);
        return new(reports,counts,counts[status],(long)offset+reports.Count<counts[status]);
    }

    public JsonObject Review(long id,string status,string note,string reviewer,DateTimeOffset now)
    {
        if (!Status(status) || Trim(note,500)!=note.Trim()) throw new WoodpeckerError(400,"复审状态或备注无效");
        using var db=database.Open();
        using var write=db.BeginWrite("WoodpeckerStore.Review");
        using var tx=write.Transaction;
        using var cmd=Command(db,tx,"UPDATE woodpecker_reports SET status=$state,review_note=$note,reviewed_by=$by,reviewed=$now WHERE id=$id",
            ("state",status),("note",note.Trim()),("by",reviewer),("now",now.ToUnixTimeMilliseconds()),("id",id));
        try { if(cmd.ExecuteNonQuery()!=1) throw new WoodpeckerError(404,"未找到该举报"); }
        catch(Exception e) when(DbErrors.IsUniqueViolation(e)) { throw new WoodpeckerError(409,"同一记录已有待审举报"); }
        cmd.CommandText="INSERT INTO woodpecker_reviews(report_id,reviewed,reviewer,status,note) VALUES($id,$now,$by,$state,$note)";
        cmd.ExecuteNonQuery();
        var result=ReadReport(db,tx,id);
        tx.Commit();
        return result;
    }
}
