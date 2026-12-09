using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DfoServer.Game.Fame;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace DfoServer.Network.Management;

internal sealed class FameWebToken(string? secret)
{
    readonly byte[] key = string.IsNullOrWhiteSpace(secret) ? RandomNumberGenerator.GetBytes(32) :
        SHA256.HashData(Encoding.UTF8.GetBytes("dnf90-invite-web-v1:" + secret.Trim()));

    public string Issue(string account, ushort id, string name, DateTimeOffset now)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { a = account, c = id.ToString(), n = name,
            i = now.ToUnixTimeSeconds(), e = now.AddMinutes(30).ToUnixTimeSeconds() });
        string body = WebEncoders.Base64UrlEncode(payload);
        return body + "." + WebEncoders.Base64UrlEncode(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(body)));
    }

    public ushort? Verify(string token, DateTimeOffset now)
    {
        if (token.Length is 0 or > 480) return null;
        var parts = token.Split('.');
        if (parts.Length != 2) return null;
        try
        {
            var sig = WebEncoders.Base64UrlDecode(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(sig, HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(parts[0])))) return null;
            using var doc = JsonDocument.Parse(WebEncoders.Base64UrlDecode(parts[0]));
            var p = doc.RootElement;
            if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty("e", out var exp) && exp.TryGetInt64(out long end)
                && end >= now.ToUnixTimeSeconds() && p.TryGetProperty("c", out var c) && c.ValueKind == JsonValueKind.String
                && ushort.TryParse(c.GetString(), out var id) && id != 0 && p.TryGetProperty("a", out var a)
                && a.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(a.GetString())) return id;
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidOperationException) { }
        return null;
    }
}

internal sealed class FameHttpEndpoints(FameLeaderboard board, FameWebToken signer, TimeProvider clock, string? resourcesDirectory = null)
{
    static readonly int[] JobGroups = [0,1,2,3,4,2,5,1,3,0,3,0,6,7,4,0];
    readonly string assets = ResolveAssets(resourcesDirectory);

    static string ResolveAssets(string? resourcesDirectory)
    {
        if (!string.IsNullOrWhiteSpace(resourcesDirectory))
        {
            string external = Path.Combine(resourcesDirectory, "Fame");
            if (Directory.Exists(external)) return external;
        }
        string local = Path.Combine(AppContext.BaseDirectory, "Resources", "Fame");
        if (Directory.Exists(local)) return local;
        string? asmDir = Path.GetDirectoryName(typeof(FameHttpEndpoints).Assembly.Location);
        if (!string.IsNullOrEmpty(asmDir))
        {
            string beside = Path.Combine(asmDir, "Resources", "Fame");
            if (Directory.Exists(beside)) return beside;
        }
        return local;
    }

    public async Task Run(string listen, CancellationToken stop)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(listen);
        await using var app = builder.Build();
        Map(app);
        await app.StartAsync(stop);
        await app.WaitForShutdownAsync(stop);
    }

    internal void Map(WebApplication app)
    {
        app.MapMethods("/fame-rank", ["GET","HEAD"], (HttpContext ctx) => {
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.File(Path.Combine(assets,"leaderboard.html"), "text/html; charset=utf-8");
        });
        app.MapMethods("/fame-rank/badge/{rank:int}.png", ["GET","HEAD"], (int rank, HttpContext ctx) => {
            if (rank is < 0 or > 6) return Results.NotFound();
            int group = int.TryParse(ctx.Request.Query["job"], out var j) && j >= 0 && j < JobGroups.Length ? JobGroups[j] : 0;
            ctx.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.File(Path.Combine(assets,$"{group}-{rank}.png"), "image/png");
        });
        app.MapGet("/api/fame/leaderboard", (HttpContext ctx) => {
            var q = ctx.Request.Query;
            static int Number(string? s, int fallback) => int.TryParse(s, out var i) ? i : fallback;
            var now = clock.GetUtcNow();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            ctx.Response.Headers.CacheControl = "no-store";
            try
            {
                var data = board.Query(signer.Verify(q["t"].ToString(), now), q["q"].ToString(), q["prof"].ToString(),
                    Number(q["tier"], -1), Number(q["page"],1), Number(q["size"],10),
                    q["refresh"] == "1" || bool.TryParse(q["refresh"], out bool refresh) && refresh, now, deadline.Token);
                return Results.Json(new { ok = true, data });
            }
            catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
            {
                return Results.Json(new { ok = false, message = "名望榜读取超时" }, statusCode: 503);
            }
        });
    }
}
