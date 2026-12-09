using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DfoServer.Game.Auth;
using System.Threading.RateLimiting;
using DfoServer.Game.Woodpecker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace DfoServer.Network.Management;

internal sealed class WoodpeckerWebEndpoints
{
    const string Api="/api/woodpecker";
    const string GmReports="/api/v1/anti-cheat/woodpecker-reports";
    static readonly TimeSpan Lifetime=TimeSpan.FromMinutes(15);
    readonly WoodpeckerService service;
    readonly string reviewer;
    readonly byte[]? adminKey;
    readonly string? rawFallbackToken;
    readonly WoodpeckerTickets tickets;
    readonly Dictionary<string,byte[]> assets=new(StringComparer.Ordinal);

    internal WoodpeckerWebEndpoints(WoodpeckerService service,string reviewer,string? gmKey,string? fallbackGmToken = null)
    {
        if(string.IsNullOrWhiteSpace(reviewer) || reviewer.Length>128 || reviewer.Any(char.IsControl)) throw new ArgumentException("GM 名称无效");
        if(!string.IsNullOrEmpty(gmKey) && (gmKey.Length!=64 || !gmKey.All(char.IsAsciiHexDigit))) throw new ArgumentException("GM 密钥需要 32 字节十六进制随机数");
        this.service=service;
        this.reviewer=reviewer;
        adminKey=!string.IsNullOrEmpty(gmKey) ? Convert.FromHexString(gmKey)
            : !string.IsNullOrEmpty(fallbackGmToken) ? SHA256.HashData(Encoding.UTF8.GetBytes(fallbackGmToken))
            : null;
        rawFallbackToken=string.IsNullOrEmpty(gmKey) && !string.IsNullOrEmpty(fallbackGmToken) ? fallbackGmToken : null;
        tickets=service.Tickets;
        foreach(string name in new[]{"player.html","player.js","player.css","gm.html","gm.js","gm.css"})
        {
            using var stream=typeof(WoodpeckerWebEndpoints).Assembly.GetManifestResourceStream("DfoServer.Woodpecker."+name)
                ?? throw new InvalidDataException("缺少啄木鸟页面资源 "+name);
            using var bytes=new MemoryStream();
            stream.CopyTo(bytes);
            assets.Add(name,bytes.ToArray());
        }
    }

    static string Cookie(HttpContext c,string role) => (c.Request.IsHttps ? "__Host-" : "")+"D95Woodpecker"+role;
    static CookieOptions Options(HttpContext c) => new() { HttpOnly=true, Secure=c.Request.IsHttps, SameSite=SameSiteMode.Strict, Path="/", MaxAge=Lifetime, IsEssential=true };
    void Start(HttpContext c,string role,WoodpeckerPlayer? actor) =>
        c.Response.Cookies.Append(Cookie(c,role),tickets.New(role,actor,Lifetime),Options(c));
    WoodpeckerPlayer Player(HttpContext c) => tickets.Session(c.Request.Cookies[Cookie(c,"Player")],"Player")!;
    void Gm(HttpContext c) => tickets.Session(c.Request.Cookies[Cookie(c,"GM")],"GM");
    IResult End(HttpContext c,string role)
    {
        tickets.Logout(c.Request.Cookies[Cookie(c,role)],role);
        c.Response.Cookies.Delete(Cookie(c,role),Options(c));
        return Ok(new {});
    }
    static IResult Ok(object data) => Results.Json(new { ok=true,data });
    static IResult Fail(int status,string message,object? data=null) => Results.Json(new {ok=false,message,data},statusCode:status);

    // 共享 Kestrel 时仅处理自己拥有的路径。支持本机回环或显式配置的公网 origin（含游戏内嵌 Awesomium HTTP 页）。
    internal void Map(WebApplication app,Uri? origin,AuthenticationService auth)
    {
        if(origin!=null && (origin.Scheme is not ("https" or "http") ||
            origin.AbsolutePath!="/" || origin.UserInfo!="" || origin.Query!="" || origin.Fragment!=""))
            throw new ArgumentException("Woodpecker origin 无效");
        app.Use(async(c,next)=>
        {
            var path=c.Request.Path;
            if(!path.StartsWithSegments("/woodpecker") && !path.StartsWithSegments(Api) && !path.StartsWithSegments(GmReports))
            { await next(); return; }
            var h=c.Response.Headers;
            h.CacheControl="no-store";
            h["Referrer-Policy"]="no-referrer";
            h.XContentTypeOptions="nosniff";
            h.ContentSecurityPolicy="default-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            string requested=c.Request.Scheme+"://"+c.Request.Host.Value;
            bool loopback=c.Connection.RemoteIpAddress is {} ip && IPAddress.IsLoopback(ip) &&
                c.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";
            bool originMatched=origin!=null && string.Equals(origin.GetLeftPart(UriPartial.Authority),requested,StringComparison.OrdinalIgnoreCase);
            bool hostPortMatches=origin!=null && string.Equals(origin.Host,c.Request.Host.Host,StringComparison.OrdinalIgnoreCase) &&
                (c.Request.Host.Port ?? (c.Request.IsHttps ? 443 : 80))==c.Connection.LocalPort;
            if ((!loopback && !originMatched && !hostPortMatches) ||
                c.Request.Headers.TryGetValue("Origin",out var source) && source!=requested ||
                c.Request.Headers["Sec-Fetch-Site"]=="cross-site" && !path.Equals("/woodpecker"))
            { await Fail(403,"来源未获授权").ExecuteAsync(c); return; }
            if(!path.StartsWithSegments("/woodpecker") && path!=Api+"/open" && c.Request.Headers["X-Woodpecker-Request"]!="1")
            { await Fail(403,"请求缺少页面验证头").ExecuteAsync(c); return; }
            try { await next(); }
            catch(WoodpeckerError e) { await Fail(e.Status,e.Message,e.Detail).ExecuteAsync(c); }
            catch(JsonException) { await Fail(400,"JSON 格式无效").ExecuteAsync(c); }
            catch(BadHttpRequestException e) { await Fail(e.StatusCode,"请求体无效").ExecuteAsync(c); }
        });

        // 启动器使用既有登录摘要取票。全站限流同时限制 PBKDF2 的 CPU 开销。
        var admission=new TokenBucketRateLimiter(new()
        {
            TokenLimit=16, TokensPerPeriod=8, ReplenishmentPeriod=TimeSpan.FromSeconds(1),
            QueueLimit=0, AutoReplenishment=true
        });
        app.Lifetime.ApplicationStopped.Register(admission.Dispose);
        app.MapPost(Api+"/open",async(HttpContext c)=>
        {
            using var permit=admission.AttemptAcquire();
            if (!permit.IsAcquired) throw new WoodpeckerError(429,"取票请求过于频繁，请稍后重试");
            var input=await Body<LauncherLogin>(c);
            if (!LoginCredentials.IsAccount(input.Account ?? "") || !LoginCredentials.IsDigest(input.Digest ?? ""))
                throw WoodpeckerError.Login();
            var login=auth.Verify(input.Account!,input.Digest!.ToLowerInvariant(),c.Connection.RemoteIpAddress ?? IPAddress.None,
                "matched-client",TimeSpan.FromMinutes(1)).Identity ?? throw WoodpeckerError.Login();
            string token=service.IssueForLogin(login);
            return Results.Json(new { ok=true,token,url="/woodpecker?t="+token });
        });
        app.MapGet("/woodpecker",(HttpContext c)=>
        {
            if(c.Request.Query.TryGetValue("t",out var value))
            {
                if(value.Count!=1) throw WoodpeckerError.Login();
                var actor=tickets.Exchange(value.ToString());
                service.Authorize(actor);
                Start(c,"Player",actor);
                return Asset("player.html");
            }
            var p=Player(c);
            service.Authorize(p);
            return Asset("player.html");
        });
        app.MapGet("/woodpecker/assets/{name}",(string name)=>name.EndsWith(".html",StringComparison.Ordinal) ? Results.NotFound() : Asset(name));
        app.MapGet(Api+"/meta",(HttpContext c)=>
        {
            var p=Player(c);
            return Ok(service.Meta(p));
        });
        app.MapGet(Api+"/clears",(HttpContext c)=>
        {
            var p=Player(c);
            var q=c.Request.Query;
            return Ok(service.Clears(p,q["dungeon"].ToString(),q["sort"].ToString(),q["range"].ToString()));
        });
        app.MapPost(Api+"/report",async(HttpContext c)=>
        {
            var p=Player(c);
            var req=await Body<ReportBody>(c);
            if(!ushort.TryParse(req.SuspectCharacterId,NumberStyles.None,CultureInfo.InvariantCulture,out var suspect))
                throw new WoodpeckerError(400,"角色编号无效");
            var result=await service.Report(p,suspect,
                (req.CompletionHash ?? "").Trim(),req.Reason ?? "");
            return Ok(result);
        });
        app.MapPost(Api+"/logout",(HttpContext c)=>End(c,"Player"));
        if (adminKey is null) return;
        app.MapGet("/woodpecker/gm",()=>Asset("gm.html"));
        app.MapPost(Api+"/gm/session",async(HttpContext c)=>
        {
            string key=(await Body<GmLogin>(c)).Key ?? "";
            bool hexOk=rawFallbackToken is null && key.Length==64 && key.All(char.IsAsciiHexDigit) &&
                CryptographicOperations.FixedTimeEquals(adminKey,Convert.FromHexString(key));
            bool tokenOk=rawFallbackToken is not null && !string.IsNullOrEmpty(key) &&
                CryptographicOperations.FixedTimeEquals(adminKey,SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            if(!hexOk && !tokenOk) throw new WoodpeckerError(401,"GM 凭据无效");
            Start(c,"GM",null);
            return Ok(new { reviewer });
        });
        app.MapPost(Api+"/gm/logout",(HttpContext c)=>End(c,"GM"));
        app.MapGet(GmReports,(HttpContext c)=>
        {
            Gm(c);
            var q=c.Request.Query;
            if(q.Any(kv=>kv.Value.Count!=1 || kv.Key is not ("status" or "limit" or "offset" or "search")))
                throw new WoodpeckerError(400,"筛选参数无效");
            return Ok(service.List(q["status"].FirstOrDefault() ?? "all",q["search"].ToString().Trim(),Number("limit",50),Number("offset",0)));
            int Number(string key,int fallback) => !q.ContainsKey(key) ? fallback :
                int.TryParse(q[key],NumberStyles.None,CultureInfo.InvariantCulture,out int n) ? n : -1;
        });
        app.MapPost(GmReports+"/{id:long}/review",async(HttpContext c,long id)=>
        {
            Gm(c);
            var req=await Body<ReviewBody>(c);
            return Ok(service.Review(id,req.Status ?? "",req.ReviewNote ?? "",reviewer));
        });
    }
    internal void MapLocalStats(WebApplication app, Func<System.Data.Common.DbConnection> open)
    {
        // 复用本宿主的玩家 cookie，读取统计前后均复核游戏中的账号和选角代数。
        app.UseWhen(c => c.Request.Path.StartsWithSegments("/local/player-stats"), branch =>
            branch.Use(async (c,next) =>
            {
                try
                {
                    var player = Player(c);
                    c.User = new(new System.Security.Claims.ClaimsIdentity(
                        [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, player.Account)], "WoodpeckerPlayer"));
                }
                catch (WoodpeckerError) { }
                await next();
            }));
        Xiaoyue.XiaoyueLocalEndpoints.MapLocalPlayerStats(app, (c, stop) =>
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                var p = Player(c);
                service.Authorize(p);
                return ValueTask.FromResult<Xiaoyue.StatsIdentity?>(new(p.Account,p.Id,p.Generation,p.Epoch));
            }
            catch (WoodpeckerError) { return ValueTask.FromResult<Xiaoyue.StatsIdentity?>(null); }
        }, open, service.Clock);
    }

    IResult Asset(string name) => assets.TryGetValue(name,out var bytes) ? Results.Bytes(bytes,Path.GetExtension(name) switch {
        ".html"=>"text/html; charset=utf-8",".js"=>"application/javascript; charset=utf-8",_=>"text/css; charset=utf-8" }) : Results.NotFound();
    sealed record ReportBody(string? SuspectCharacterId,string? CompletionHash,string? Reason);
    sealed record ReviewBody(string? Status,string? ReviewNote);
    sealed record LauncherLogin(string? Account,string? Digest);
    sealed record GmLogin(string? Key);
    static async Task<T> Body<T>(HttpContext c) where T:class
    {
        if(!c.Request.HasJsonContentType()) throw new WoodpeckerError(415,"需要 application/json");
        if(c.Request.ContentLength>4096) throw new WoodpeckerError(413,"请求体超过 4096 字节");
        var limit=c.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if(limit is {IsReadOnly:false}) limit.MaxRequestBodySize=4096;
        using var buffer=new MemoryStream();
        byte[] chunk=new byte[1024];
        int n;
        while((n=await c.Request.Body.ReadAsync(chunk,c.RequestAborted))>0)
        {
            if(buffer.Length+n>4096) throw new WoodpeckerError(413,"请求体超过 4096 字节");
            buffer.Write(chunk,0,n);
        }
        return JsonSerializer.Deserialize<T>(buffer.GetBuffer().AsSpan(0,(int)buffer.Length),JsonSerializerOptions.Web)
            ?? throw new WoodpeckerError(400,"JSON 请求为空");
    }
}
