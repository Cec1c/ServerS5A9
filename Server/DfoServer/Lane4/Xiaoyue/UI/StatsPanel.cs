using System.Buffers.Binary;
using System.Globalization;

namespace DfoServer.Xiaoyue;

// Native UI adapter maps Text/Visible by exact XUI ID. All methods run on the client UI thread.
public sealed record PanelView(Dictionary<string,string> Text, Dictionary<string,bool> Visible);
public enum PanelAction { None, Refresh, OpenRanking, OpenBattlePass, Close }
public sealed class StatsPanel
{
    static readonly int[][] Groups=[[5,1],[2,3,4],[0,6,7],[13,14,15,16],[8,9,10,11,12]];
    static readonly string[] Columns=["疲劳","深渊通关","史诗","粉装","传说","适级通关","无色","金币养成",
        "强化","增幅","锻造","修理","附魔","史诗之路","魔界裂缝","时空裂缝","其他地下城"];
    static readonly string[] Titles=["通关","装备","消耗","史诗来源","金币明细"];
    StatsSnapshot? snapshot;
    StatsRequest? pending;
    DateTimeOffset deadline;
    uint sequence, displayedEpoch;
    int period,group,column,page;
    bool ascending,all,menu;
    string status="";

    public byte[] Refresh(uint connectionEpoch,DateTimeOffset now)
    {
        if(connectionEpoch==0) throw new ArgumentOutOfRangeException(nameof(connectionEpoch));
        if(displayedEpoch!=0 && connectionEpoch!=displayedEpoch) Close();
        displayedEpoch=connectionEpoch;
        sequence=sequence==uint.MaxValue?1:sequence+1;
        pending=new(3,sequence,connectionEpoch);
        deadline=now.AddSeconds(6);
        status="正在读取账号统计……";
        byte[] body=new byte[12];
        "PSQ3"u8.CopyTo(body);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4),sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8),connectionEpoch);
        return body;
    }

    public void Close()
    {
        pending=null; snapshot=null; displayedEpoch=0;
        period=group=column=page=0;
        ascending=all=menu=false;
        status="";
    }

    public void Tick(DateTimeOffset now)
    {
        if(pending is not null && now>=deadline)
        { pending=null; status="读取超时，请刷新"; }
    }

    public bool Receive(byte[] body,DateTimeOffset now)
    {
        Tick(now);
        if(pending is not { } request) return false;
        try
        {
            ushort result=StatsWire.Status(body,request);
            if(result==0) snapshot=StatsWire.Decode(body,request);
            status=result switch {0=>"更新于 "+snapshot!.UpdatedAt.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture),
                2=>"统计查询繁忙，请稍后刷新",5=>"角色明细超过窗口容量，请使用管理统计页",_=>"读取统计失败，请刷新"};
            pending=null;
            page=0;
            return true;
        }
        catch(InvalidDataException){return false;}
    }

    public PanelAction Click(string id)
    {
        for(int i=0;i<3;i++)
            if(id=="PS_TAB_"+i){period=i;page=0;menu=false;return PanelAction.None;}
        for(int i=0;i<5;i++)
        {
            if(id=="PS_GROUP_"+i){group=i;column=page=0;ascending=menu=false;return PanelAction.None;}
            if(id=="PS_SORT_"+i && menu && i<Groups[group].Length)
            {
                ascending=column==i && !ascending;
                column=i;page=0;menu=false;return PanelAction.None;
            }
        }
        switch(id)
        {
            case "PS_CLOSE": Close();return PanelAction.Close;
            case "PS_RANK": return PanelAction.OpenRanking;
            case "PS_BATTLEPASS": return PanelAction.OpenBattlePass;
            case "PS_REFRESH": return PanelAction.Refresh;
            case "PS_PREV": page=Math.Max(0,page-1);break;
            case "PS_NEXT": page++;break;
            case "PS_ROLE_MODE": all=!all;page=0;break;
            case "PS_SORT_MENU": menu=!menu;break;
        }
        return PanelAction.None;
    }

    public PanelView Render()
    {
        var text=new Dictionary<string,string>();
        var visible=new Dictionary<string,bool>();
        var p=snapshot?.Periods[period];
        var fields=Groups[group];
        var rows=p?.Roles.Where(r=>all || fields.Any(i=>r.Values[i]!=0)) ?? [];
        var sorted=(ascending?rows.OrderBy(r=>r.Values[fields[column]]):rows.OrderByDescending(r=>r.Values[fields[column]])).ToArray();
        int pages=Math.Max(1,(sorted.Length+6)/7);
        page=Math.Clamp(page,0,pages-1);
        text["PS_STATUS"]=status;
        text["PS_ACCOUNT"]=snapshot is null?"正在识别冒险团……":snapshot.Adventure+"  ·  "+snapshot.Name;
        text["PS_RANGE"]=p is null?"":p.From.Length==0?"累计":p.From+" — "+p.Through;
        text["PS_SUMMARY_TITLE"]=Titles[group]+" · 账号汇总";
        text["PS_ROLE_TITLE"]="角色贡献";
        text["PS_COL_0"]="角色";
        text["PS_PAGE"]=$"{page+1} / {pages}";
        for(int i=0;i<3;i++) visible["PS_TAB_ACT_"+i]=i==period;
        for(int i=0;i<5;i++)
        {
            visible["PS_GRP_ACT_"+i]=i==group;
            bool used=i<fields.Length;
            foreach(string prefix in new[]{"PS_CARD_","PS_LABEL_","PS_VALUE_"}) visible[prefix+i]=used;
            visible["PS_SORT_"+i]=visible["PS_SORT_TEXT_"+i]=used && menu;
            string label=used?Columns[fields[i]]:"";
            text["PS_LABEL_"+i]=text["PS_COL_"+(i+1)]=label;
            text["PS_SORT_TEXT_"+i]=label+(used && i==column?(ascending?" ↑":" ↓"):"");
            text["PS_VALUE_"+i]=used && p is not null?p.Totals[fields[i]].ToString(CultureInfo.InvariantCulture):"";
        }
        for(int i=0;i<7;i++)
        {
            var row=sorted.ElementAtOrDefault(page*7+i);
            text[$"PS_CELL_{i}_0"]=row is null?"":(row.Id==snapshot!.CharacterId?"[当前] ":"")+row.Name;
            for(int j=0;j<5;j++) text[$"PS_CELL_{i}_{j+1}"]=row is not null && j<fields.Length?
                row.Values[fields[j]].ToString(CultureInfo.InvariantCulture):"";
        }
        return new(text,visible);
    }
}
