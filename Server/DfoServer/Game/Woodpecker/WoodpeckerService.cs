using DfoServer.Game.Session;

namespace DfoServer.Game.Woodpecker;

internal sealed class WoodpeckerService(IWoodpeckerStore store, OnlineSessionDirectory online, TimeProvider? clock=null)
{
    internal readonly TimeProvider Clock = clock ?? TimeProvider.System;
    internal readonly WoodpeckerTickets Tickets = new(clock ?? TimeProvider.System);

    // 身份只从服务端当前会话读取。菜单转发层把返回值交还发起请求的连接。
    public string IssueForMenu(GameSession session)
    {
        var p=session.BindWoodpecker();
        if (!ReferenceEquals(online.Find(p.Account),session)) throw WoodpeckerError.Login();
        return session.WithWoodpecker(p,_=> { store.Authorize(p); return Tickets.Menu(p); });
    }

    internal string IssueForLogin(Auth.AuthenticatedIdentity login)
    {
        var session=online.Find(login.AccountId) ?? throw WoodpeckerError.Login();
        var actor=session.BindWoodpecker();
        if (actor.Account!=login.AccountId || actor.AuthRevision!=login.AuthGeneration) throw WoodpeckerError.Login();
        return session.WithWoodpecker(actor,_=>session.IssueWoodpeckerMenuTicket());
    }

    GameSession Game(WoodpeckerPlayer actor) => online.Find(actor.Account) ?? throw WoodpeckerError.Login();
    internal void Authorize(WoodpeckerPlayer p) => Game(p).WithWoodpecker(p,_=> { store.Authorize(p); return true; });
    internal object Meta(WoodpeckerPlayer p) => Game(p).WithWoodpecker(p,_=>store.Meta(p,Clock.GetUtcNow()));
    internal object Clears(WoodpeckerPlayer p,string dungeon,string sort,string range) =>
        Game(p).WithWoodpecker(p,_=>store.Clears(p,dungeon,sort,range,Clock.GetUtcNow()));
    internal Task<WoodpeckerReportResult> Report(WoodpeckerPlayer p,ushort suspect,string hash,string reason) =>
        Game(p).SubmitWoodpecker(p,ch=>store.Report(p,ch.Revision,ch.Inventory.Gold,suspect,hash,reason,Clock.GetUtcNow()));
    internal WoodpeckerPage List(string status,string search,int limit,int offset) => store.List(status,search,limit,offset);
    internal System.Text.Json.Nodes.JsonObject Review(long id,string status,string note,string reviewer) =>
        store.Review(id,status,note,reviewer,Clock.GetUtcNow());
}
