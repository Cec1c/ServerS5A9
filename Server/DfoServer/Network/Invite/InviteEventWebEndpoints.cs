using System.Net;
using System.Text.Json;
using DfoServer.Game.Auth;
using DfoServer.Game.Invite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace DfoServer.Network.Invite;

internal static class InviteEndpoints
{
    const int MaxBody = 4096;
    sealed record Input(string? Token, string? Code, string? Account, string? Digest);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { MaxDepth = 4, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };

    public static void Map(WebApplication app, InviteService service, AuthenticationService auth, Action<string>? log = null)
    {
        byte[] Asset(string name)
        {
            using var stream = typeof(InviteEndpoints).Assembly.GetManifestResourceStream("DfoServer.InviteWeb." + name)
                ?? throw new InvalidDataException("缺少邀请页资源 " + name);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
        var html = Asset("index.html");
        var bg = Asset("bg.jpg");
        app.MapMethods("/invite", ["GET","HEAD"], (HttpContext ctx) => SendAsset(ctx,html,"text/html; charset=utf-8",false));
        app.MapMethods("/invite/bg.jpg", ["GET","HEAD"], (HttpContext ctx) => SendAsset(ctx,bg,"image/jpeg",true));
        var admission = new System.Threading.RateLimiting.TokenBucketRateLimiter(new()
        {
            TokenLimit = 16, TokensPerPeriod = 8, ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0, AutoReplenishment = true
        });
        app.Lifetime.ApplicationStopped.Register(admission.Dispose);
        app.MapPost("/api/invite/open", (HttpContext ctx) => Respond(ctx, async () =>
        {
            var request = await Body(ctx);
            if (!LoginCredentials.IsAccount(request.Account ?? "") || !LoginCredentials.IsDigest(request.Digest ?? ""))
                throw InviteError.Unauthorized();
            using var permit = admission.AttemptAcquire();
            if (!permit.IsAcquired) throw new InviteError(429,"请求过于频繁，请稍后再试。");
            var identity = auth.Verify(request.Account!,request.Digest!.ToLowerInvariant(),
                ctx.Connection.RemoteIpAddress ?? IPAddress.None,"matched-client",TimeSpan.FromMinutes(30)).Identity
                ?? throw InviteError.Unauthorized();
            var token = service.IssueForLogin(identity);
            return new { ok = true, token, url = "/invite?t=" + token };
        }, log));
        Task Status(HttpContext ctx) => Respond(ctx, () =>
            Task.FromResult<object>(new { ok = true, data = service.Status(ctx.Request.Query["t"]) }), log);
        app.MapGet("/api/invite/status", Status);
        app.MapPost("/api/invite/bind", (HttpContext ctx) => Respond(ctx, async () =>
        {
            var request = await Body(ctx);
            return new { ok = true, message = "绑定成功，已更新活动进度。", data = service.Bind(request.Token,request.Code) };
        }, log));
        app.MapPost("/api/invite/claim", (HttpContext ctx) => Respond(ctx, async () =>
        {
            var request = await Body(ctx);
            return new { ok = true, message = "领取成功，三项奖励已发至当前角色邮箱。", data = service.Claim(request.Token) };
        }, log));
    }

    static async Task<Input> Body(HttpContext ctx)
    {
        var request = ctx.Request;
        if (request.ContentLength > MaxBody) throw new InviteError(413,"请求内容过长。");
        if (!request.HasJsonContentType()) throw new InviteError(415,"需要 JSON 请求。");
        if (request.Headers.Origin is { Count: >0 } origin &&
            !string.Equals(origin.ToString(),request.Scheme + "://" + request.Host.Value,StringComparison.OrdinalIgnoreCase))
            throw new InviteError(403,"请求来源无效。");
        var bytes = new byte[MaxBody + 1];
        int length = await request.Body.ReadAtLeastAsync(bytes,bytes.Length,throwOnEndOfStream:false,ctx.RequestAborted);
        if (length > MaxBody) throw new InviteError(413,"请求内容过长。");
        return JsonSerializer.Deserialize<Input>(bytes.AsSpan(0,length),Json) ?? throw new InviteError(400,"请求格式不正确。");
    }

    static async Task Respond(HttpContext ctx, Func<Task<object>> run, Action<string>? log)
    {
        Headers(ctx,false);
        object body;
        try { body = await run(); }
        catch (InviteError error) { ctx.Response.StatusCode = error.Status; body = new { ok=false,message=error.Message }; }
        catch (JsonException) { ctx.Response.StatusCode=400; body=new { ok=false,message="请求格式不正确。" }; }
        catch (BadHttpRequestException e) { ctx.Response.StatusCode=e.StatusCode; body=new { ok=false,message="请求无效。" }; }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested) { return; }
        catch (Exception e)
        {
            log?.Invoke(e.GetType().Name);
            ctx.Response.StatusCode=500;
            body = new { ok=false,message="活动请求处理失败，请稍后重试。" };
        }
        await ctx.Response.WriteAsJsonAsync(body,cancellationToken:ctx.RequestAborted);
    }

    static void Headers(HttpContext ctx, bool cache)
    {
        ctx.Response.Headers.CacheControl = cache ? "public, max-age=86400" : "no-store";
        ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
        ctx.Response.Headers.XContentTypeOptions = "nosniff";
    }

    static async Task SendAsset(HttpContext ctx, byte[] bytes, string type, bool cache)
    {
        Headers(ctx,cache);
        ctx.Response.ContentType = type;
        ctx.Response.ContentLength = bytes.Length;
        if (!HttpMethods.IsHead(ctx.Request.Method))
            await ctx.Response.Body.WriteAsync(bytes,ctx.RequestAborted);
    }
}
