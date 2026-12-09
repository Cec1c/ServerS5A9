using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using DfoServer.Game.Accounts;
using DfoServer.Game.Auth;
using DfoServer.Game.Fame;
using DfoServer.Game.Invite;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Characters;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Towns;
using DfoServer.Infrastructure;
using DfoServer.Network;
using DfoServer.Network.Builders;
using DfoServer.Network.Handlers;
using DfoServer.Network.Handlers.Inventory;
using DfoServer.Network.Invite;
using DfoServer.Network.Management;
using DfoServer.Network.Protocol;
using DfoServer.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing;

internal static class ExtensionRouteTests
{
    public static async Task Run(string path)
    {
        int start = Count;
        var clock = TimeProvider.System;
        var repo = new CharacterRepository(path);
        var auth = new AuthenticationService(new AuthenticationRepository(path));
        const string account = "route95";
        auth.Create(account, LoginCredentials.DevelopmentDigest);
        using var owner = new AccountOwners().Acquire(account, () => {});
        var login = auth.Verify(account, LoginCredentials.DevelopmentDigest, IPAddress.Loopback, "matched-client", TimeSpan.FromMinutes(30)).Identity!;
        var place = new Location(38,1,450,234);
        var towns = new TownCatalog(new Dictionary<(byte,byte),TownArea>(), place, place, new TownDock(0,[],[]), [], new Dictionary<uint,uint[]>());
        var templates = Enumerable.Range(0,8).Select(slot => new ItemTemplate(401+slot,ItemKind.Avatar,(byte)slot,
            1,0,1,0,2,3,"",ushort.MaxValue,0,"") { RareSkyPart=true }).ToDictionary(t => t.Id);
        var equipment = templates.Keys.ToDictionary(id => id, id => id + ".equ");
        var items = new ItemCatalog(null!,equipment,new Dictionary<int,string>(),0);
        items.PrefillTemplates(templates);
        var created = repo.Create(owner,new("RouteTest",place,place) {
            Inventory=new([.. templates.Values.Select(t => new InventoryItem(0,new(InventoryListType.Equipment,t.EquipmentSlot),
                new(t.Id,ItemKind.Avatar,0)) { Avatar=new() })]) });
        var session = new GameSession(repo,towns,owner,login);
        var online = new OnlineSessionDirectory();
        var invite = new InviteService(repo,new InviteToken(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),items.Get,online,clock);
        online.InviteMenuIssuer = invite.IssueForMenu;
        online.Register(owner,session);
        session.Select(created.Slot);
        session.MarkReady();
        var character = session.Selected!;
        var jobs = new CharacterCatalog(new Dictionary<byte,CharacterProfile>{[0]=new(0,null!,[])});
        var rules = FameRules.Default;
        var calculator = new Fame95Adapter(items,null!,_ => 0,equipment,new Dictionary<int,string>(),rules);
        var score = calculator.Calculate(character,clock.GetUtcNow());
        That(score.Total>0, "穿戴八件的角色有真实名望");
        var row = new FameRankRow(character.Id,character.Name,0,"冒险家",character.Level,score.Total,score.Core,score.Other,
            score.RankIndex,score.RankName,FamePackets.Categories(score),0);
        var board = new FameLeaderboard(_ => [row],(id,_) => id==row.Id ? row : null,[..rules.RankNames],[..rules.RankThresholds]);
        var signer = new FameWebToken(null);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        var wood = WoodpeckerRuntime.Create(path,repo,jobs,online,clock,calculator,null);
        session.WoodpeckerMenuIssuer = () => wood.Service.IssueForMenu(session);
        wood.Endpoints.Map(app,null,auth);
        wood.Endpoints.MapLocalStats(app,repo.OpenXiaoyueConnection);
        InviteEndpoints.Map(app,invite,auth);
        new FameHttpEndpoints(board,signer,clock).Map(app);
        await app.StartAsync();
        string origin = app.Urls.Single();
        var fame = new FameHandler(calculator,new(jobs),online,signer,_ => origin,clock,board,origin);
        var registry = new GameCommandRegistry();
        fame.Register(registry);
        new QuickSwapHandler(repo,clock,fame,items).Register(registry);
        registry.Seal();
        using var stop = new CancellationTokenSource();
        using var stream = new MemoryStream();
        var sent = new List<(byte Kind, ushort Opcode, byte[] Body)>();
        await using var sender = new GameConnectionSender(owner,stream,stop,0,(k,op,_,b,_) => sent.Add((k,op,b.ToArray())));
        var context = new GameConnectionContext(new(1,IPAddress.Loopback,stream,stop),owner,session,sender);
        async Task<byte[]> Exchange(ushort op, byte[] q, byte kind)
        {
            sent.Clear();
            var result = await registry.DispatchAsync(context,new Packet(1,op,q));
            That(result==CommandResult.Handled && sent.Count==1 && sent[0].Kind==kind && sent[0].Opcode==op, "扩展命令一次请求一次回包");
            return sent[0].Body;
        }

        async Task<byte[]> Swap(byte action, byte page, uint argument=0)
        {
            byte[] q = new byte[24];
            "CFQ1"u8.CopyTo(q);
            q[4]=2; q[6]=action; q[7]=page; q[8]=123; q[12]=234;
            BinaryPrimitives.WriteUInt32LittleEndian(q.AsSpan(16),argument);
            var b = await Exchange(0x7f30,q,0);
            int U32(int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
            That(b.Length==512 && b.AsSpan(0,4).SequenceEqual("CFR1"u8) && q.AsSpan(4,12).SequenceEqual(b.AsSpan(4,12)) &&
                U32(16)==character.Id && b[142]==1 && Enumerable.Range(0,8).All(i=>U32(48+4*i)==401+i), "请求回显和天空八件模板、资格位");
            That(b.AsSpan(480,4).SequenceEqual("FAM1"u8) && U32(80)==score.Total && U32(484)==score.Total &&
                U32(84)==score.Core && U32(88)==score.Other && U32(508)==score.Core && b[488]==score.RankIndex &&
                FamePackets.Categories(score).Select((v,i)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(492+i*2))==v).All(x=>x) &&
                Encoding.Unicode.GetString(b,416,6)=="冒险家" && U32(144)==character.Level, "本人完整名望及职业");
            var categories = FamePackets.Categories(score);
            That(Enumerable.Range(0,6).All(i=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(92+2*i))==categories[i]),"六分类名望");
            return b;
        }
        for (byte page=0;page<6;page++)
        {
            await Swap(1,page);
            await Swap(5,page,(uint)(65+page));
        }
        foreach (byte action in new byte[]{0,4,2})
        {
            var b = await Swap(action,0);
            That(Enumerable.Range(0,6).All(i=>b[36+i*2]==8 && b[384+i*4]==65+i) &&
                Enumerable.Range(0,8).All(i=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(256+i*4))==401+i), "同一 CFR1 保留六页计数、按键及预览");
        }
        await Swap(3,0);
        That((await Swap(2,0))[20]==2,"空页条目解析状态和共享快照并存");

        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseProxy=false }) { BaseAddress=new(origin) };
        const string stats = "/local/player-stats";
        using var anonymous = await http.GetAsync(stats);
        That(anonymous.StatusCode==HttpStatusCode.Unauthorized,"小悦匿名请求为401");
        http.DefaultRequestHeaders.Add("X-Woodpecker-Request","1");
        foreach (var (magic,page,api) in new[]{("FMRK","/fame-rank","/api/fame/leaderboard"),("INVT","/invite","/api/invite/status"),("WDPK","/woodpecker","/api/woodpecker/meta")})
        {
            var b = await Exchange(0x7f05,Encoding.ASCII.GetBytes(magic),1);
            await CheckWebReply(http,b,origin,magic,page,api,character.Name);
        }
        using (var db=repo.OpenXiaoyueConnection())
        using (var cmd=db.CreateCommand())
        {
            cmd.CommandText="INSERT INTO woodpecker_clears VALUES($id,'fixture',$account,'RouteTest',0,0,1,530,'fixture',1,$now-1000,$now,1)";
            cmd.Parameters.AddWithValue("$id",character.Id);
            cmd.Parameters.AddWithValue("$account",account);
            cmd.Parameters.AddWithValue("$now",clock.GetUtcNow().ToUnixTimeMilliseconds());
            cmd.ExecuteNonQuery();
        }
        using var clears=JsonDocument.Parse(await http.GetStringAsync("/api/woodpecker/clears"));
        That(clears.RootElement.GetProperty("data").GetProperty("records")[0].GetProperty("fame").GetInt32()==score.Total,"啄木鸟列表名望与同一角色 CFR1 相同");
        using var snapshot=JsonDocument.Parse(await http.GetStringAsync(stats));
        That(snapshot.RootElement.GetProperty("characterId").GetInt64()==character.Id &&
            snapshot.RootElement.GetProperty("periods").GetArrayLength()==3,"小悦已登录角色的三段统计");
        foreach (var pathSuffix in new[]{"/view","/view.js"})
            That((await http.GetStringAsync(stats+pathSuffix)).Length>0,"小悦本地静态资源 "+pathSuffix);
        using var peerOwner = new AccountOwners().Acquire("route-peer",()=>{});
        auth.Create(peerOwner.Account,LoginCredentials.DevelopmentDigest);
        var peerCharacter=repo.Create(peerOwner,new("RouteTarget",place,place));
        var peerSession=new GameSession(repo,towns,peerOwner);
        peerSession.Select(peerCharacter.Slot);
        peerSession.MarkReady();
        online.RegisterConnection(2,peerSession,(_,_,_)=>{});
        byte[] query=new byte[24];
        "CFQ1"u8.CopyTo(query);
        query[4]=2; query[6]=6;
        BinaryPrimitives.WriteUInt16LittleEndian(query.AsSpan(16),character.Id);
        var self=await Exchange(0x7f30,query,0);
        That(self[6]==6 && BinaryPrimitives.ReadUInt32LittleEndian(self.AsSpan(16))==character.Id &&
            self.AsSpan(480,4).SequenceEqual("FAM1"u8) &&
            BinaryPrimitives.ReadInt32LittleEndian(self.AsSpan(484))==score.Total,"按本人目标 ID 查看名望");
        BinaryPrimitives.WriteUInt16LittleEndian(query.AsSpan(16),peerCharacter.Id);
        var target=await Exchange(0x7f30,query,0);
        That(BinaryPrimitives.ReadUInt32LittleEndian(target.AsSpan(16))==peerCharacter.Id && target[6]==6 &&
            target.AsSpan(480,4).SequenceEqual("FAM1"u8) && !target.AsSpan(36,44).ContainsAnyExcept((byte)0),
            "同场景他人查询使用目标名望，保留本人私有区域");
        session.ReturnToRoster();
        using var stale=await http.GetAsync(stats);
        That(stale.StatusCode==HttpStatusCode.Unauthorized,"退回选角令网页会话失效");
        Console.WriteLine($"PASS {Count-start} 共享 CFR1、三种网页签发鉴权、啄木鸟名望及小悦 HTTP 断言");
    }

    internal static async Task CheckWebReply(HttpClient http, byte[] body, string origin, string magic, string page, string api, string character)
    {
        That(body.Length>6 && body.AsSpan(0,4).SequenceEqual("INVR"u8) &&
            BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(4))==body.Length-6,"INVR 与 UTF-8 长度");
        var url = new Uri(new UTF8Encoding(false,true).GetString(body,6,body.Length-6));
        That(url.GetLeftPart(UriPartial.Authority)==origin && url.AbsolutePath==page && url.Query.StartsWith("?t=") && url.Query.Length>3,"网页签发路径与票据");
        using var pageReply = await http.GetAsync(url);
        That(pageReply.StatusCode==HttpStatusCode.OK,magic+" 首次打开已返回页面");
        using var data = JsonDocument.Parse(await http.GetStringAsync(new Uri(url, api+(magic=="WDPK" ? "" : url.Query))));
        var view = data.RootElement.GetProperty("data");
        string? name = magic=="FMRK" ? view.GetProperty("self").GetProperty("name").GetString() : view.GetProperty("characterName").GetString();
        That(name==character,magic+" 页面 API 识别签发时的实际角色");
    }
}
