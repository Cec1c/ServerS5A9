using System.Data.Common;
using DfoServer.Persistence;
using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;

namespace DfoServer.Xiaoyue;

// The host resolver maps an authenticated HTTP principal to its currently bound game connection.
// Null also covers ambiguity, logout, revocation, expired credentials and unavailable identity.
public delegate ValueTask<StatsIdentity?> LocalStatsResolver(HttpContext request,CancellationToken cancellation);
public static class XiaoyueLocalEndpoints
{
    public static void MapLocalPlayerStats(this IEndpointRouteBuilder app,LocalStatsResolver resolve,
        Func<DbConnection> open,TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        foreach(string path in new[]{"/local/player-stats","/local/player-stats/view","/local/player-stats/view.js"})
        {
            Delegate handler = (HttpContext context) => Serve(context,resolve,open,clock,path);
            app.MapGet(path,handler);
        }
    }

    static bool IsLocal(HttpContext http)
    {
        var ip=http.Connection.RemoteIpAddress;
        if(ip is null || !IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6?ip.MapToIPv4():ip)) return false;
        var host=http.Request.Host.Host.Trim('[',']');
        if(!host.Equals("localhost",StringComparison.OrdinalIgnoreCase) &&
           !(IPAddress.TryParse(host,out var address) && IPAddress.IsLoopback(address))) return false;
        var origin=http.Request.Headers.Origin;
        return origin.Count==0 || (origin.Count==1 && string.Equals(origin[0],
            http.Request.Scheme+"://"+http.Request.Host.Value,StringComparison.OrdinalIgnoreCase));
    }

    internal static async Task<IResult> Serve(HttpContext http,LocalStatsResolver resolve,Func<DbConnection> open,
        TimeProvider clock,string path)
    {
        http.Response.Headers.CacheControl="no-store";
        http.Response.Headers.XContentTypeOptions="nosniff";
        http.Response.Headers["Referrer-Policy"]="no-referrer";
        http.Response.Headers.ContentSecurityPolicy="default-src 'none'; script-src 'self'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        if(!IsLocal(http)) return Results.StatusCode(403);
        if(!HttpMethods.IsGet(http.Request.Method)) return Results.StatusCode(405);
        if(http.User.Identity?.IsAuthenticated!=true) return Results.StatusCode(401);
        if(http.Request.Query.Count!=0) return Results.BadRequest();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var id=await resolve(http,deadline.Token);
            if(id is null || string.IsNullOrWhiteSpace(id.Account) || id.CharacterId<=0 ||
               id.OwnerGeneration<=0 || id.SelectionEpoch<=0) return Results.StatusCode(401);
            if(path is "/local/player-stats/view" or "/local/player-stats/view.js")
            {
                bool html=path.EndsWith("/view",StringComparison.Ordinal);
                string name="DfoServer.Xiaoyue."+ (html?"player-stats.html":"player-stats.js");
                using var stream=typeof(XiaoyueLocalEndpoints).Assembly.GetManifestResourceStream(name)
                    ?? throw new InvalidOperationException("Missing embedded Xiaoyue view");
                using var reader=new StreamReader(stream);
                return Results.Text(await reader.ReadToEndAsync(deadline.Token),html?"text/html; charset=utf-8":"text/javascript; charset=utf-8");
            }
            if(path!="/local/player-stats") return Results.NotFound();
            if(!XiaoyueService.QuerySlots.Wait(0)) return Results.StatusCode(429);
            try
            {
                var snapshot=await Task.Run(() =>
                {
                    using var db=open();
                    if (db is SqliteConnection sqliteDb) sqliteDb.DefaultTimeout=2;
                    using var interrupt=db.RegisterInterrupt(deadline.Token);
                    deadline.Token.ThrowIfCancellationRequested();
                    return XiaoyueStore.Read(db,id.Account,id.CharacterId,clock.GetUtcNow());
                },deadline.Token);
                if(await resolve(http,deadline.Token)!=id) return Results.StatusCode(409);
                deadline.Token.ThrowIfCancellationRequested();
                // Decimal strings preserve all signed 64-bit counters in the browser.
                string[] Numbers(long[] values)=>values.Select(n=>n.ToString(CultureInfo.InvariantCulture)).ToArray();
                return Results.Json(new {snapshot.Adventure,snapshot.Name,snapshot.CharacterId,snapshot.UpdatedAt,
                    periods=snapshot.Periods.Select(p=>new { p.Key,p.Label,p.From,p.Through,totals=Numbers(p.Totals),
                        roles=p.Roles.Select(r=>new {r.Id,r.Name,r.Deleted,values=Numbers(r.Values)}) })});
            }
            finally { XiaoyueService.QuerySlots.Release(); }
        }
        catch(InvalidDataException){return Results.StatusCode(409);}
        catch(Exception ex) when(DbErrors.IsDatabaseException(ex) || ex is OperationCanceledException or OverflowException)
        { return Results.StatusCode(503); }
    }
}
