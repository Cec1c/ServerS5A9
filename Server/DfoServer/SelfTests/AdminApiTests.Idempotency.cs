using System.Net;
using System.Text;
using DfoServer.Network.Management;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static partial class AdminApiTests
{
    static async Task IdempotencyAsync()
    {
        using var services = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        DefaultHttpContext Request(string? key = "once", string body = "{}", string method = "POST", string path = "/api/write")
        {
            var context = new DefaultHttpContext { RequestServices = services };
            context.Request.Method = method;
            context.Request.Path = path;
            context.Request.Host = new HostString("127.0.0.1", 23103);
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            context.Request.ContentType = "application/json";
            context.Request.Headers["X-GM-Request"] = "1";
            if (key is not null) context.Request.Headers["Idempotency-Key"] = key;
            context.Response.Body = new MemoryStream();
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            context.Connection.LocalIpAddress = IPAddress.Loopback;
            context.Connection.LocalPort = 23103;
            return context;
        }
        static byte[] Output(HttpContext context) => ((MemoryStream)context.Response.Body).ToArray();
        int writes = 0;
        async Task Write(HttpContext context)
        {
            Interlocked.Increment(ref writes);
            using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
            That(await reader.ReadToEndAsync() == "{}", "guard restores request body before dispatch");
            context.Response.StatusCode = 201;
            await context.Response.WriteAsJsonAsync(new { written = true });
        }
        var guard = new AdminIdempotencyGuard();
        foreach (string method in new[] { "POST", "PUT", "PATCH", "DELETE" })
        {
            int before = writes;
            var original = Request(method: method);
            await guard.InvokeAsync(original, Write);
            var replay = Request(method: method);
            await guard.InvokeAsync(replay, Write);
            That(writes == before + 1 && replay.Response.StatusCode == 201 && Output(original).SequenceEqual(Output(replay)) &&
                replay.Response.Headers["X-Idempotency-Replayed"] == "true", "all management write verbs replay without duplicate effects: " + method);
        }
        var otherPath = Request(path: "/api/other");
        await guard.InvokeAsync(otherPath, Write);
        That(writes == 5, "path and method partition the key space");
        var conflict = Request(body: "{\"changed\":true}");
        await guard.InvokeAsync(conflict, Write);
        That(conflict.Response.StatusCode == 409 && writes == 5, "different body is rejected");
        var query = Request(); query.Request.QueryString = new("?target=other");
        await guard.InvokeAsync(query, Write);
        var type = Request(); type.Request.ContentType = "text/plain";
        await guard.InvokeAsync(type, Write);
        That(query.Response.StatusCode == 409 && type.Response.StatusCode == 409 && writes == 5, "query and content-type cannot silently alias a cached write");
        foreach (string invalid in new[] { "", new string('a', 129), "tab\tkey", "non-ascii-键", "control\u007f" })
        {
            var context = Request(invalid);
            await guard.InvokeAsync(context, Write);
            That(context.Response.StatusCode == 400 && writes == 5, "malformed idempotency header rejected before side effects");
        }
        var multiple = Request(); multiple.Request.Headers.Append("Idempotency-Key", "another");
        await guard.InvokeAsync(multiple, Write);
        That(multiple.Response.StatusCode == 400, "multiple key headers rejected");
        var oversizedRequest = Request("too-large", new string('x', 128 * 1024 + 1));
        await guard.InvokeAsync(oversizedRequest, Write);
        That(oversizedRequest.Response.StatusCode == 413 && writes == 5, "chunked requests enforce body limit before dispatch");

        var now = DateTimeOffset.UtcNow;
        var bounded = new AdminIdempotencyGuard(1, () => now);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int concurrentWrites = 0;
        async Task Slow(HttpContext context)
        {
            Interlocked.Increment(ref concurrentWrites);
            entered.TrySetResult();
            await release.Task;
            await context.Response.WriteAsJsonAsync(new { ok = true });
        }
        Task running = bounded.InvokeAsync(Request(), Slow);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            now = now.AddHours(1);
            var duplicate = Request(); await bounded.InvokeAsync(duplicate, Slow);
            var full = Request("other"); await bounded.InvokeAsync(full, Slow);
            That(duplicate.Response.StatusCode == 409 && full.Response.StatusCode == 503 && concurrentWrites == 1,
                "in-flight duplicates are rejected and cannot be evicted even beyond TTL");
        }
        finally { release.TrySetResult(); await running; }
        var capacity = Request("other"); await bounded.InvokeAsync(capacity, Slow);
        var existing = Request(); await bounded.InvokeAsync(existing, Slow);
        That(capacity.Response.StatusCode == 503 && existing.Response.Headers["X-Idempotency-Replayed"] == "true" && concurrentWrites == 1,
            "capacity pressure retains unexpired completed results");
        now = now.AddMinutes(16);
        await bounded.InvokeAsync(Request(), Slow);
        That(concurrentWrites == 2, "completed records expire after 15 minutes");

        foreach (Exception fault in new Exception[] { new IOException("after commit"), new OperationCanceledException("after commit") })
        {
            var failureGuard = new AdminIdempotencyGuard();
            int effects = 0;
            Task Fail(HttpContext _) { effects++; return Task.FromException(fault); }
            var first = Request(); await failureGuard.InvokeAsync(first, Fail);
            var repeated = Request(); await failureGuard.InvokeAsync(repeated, Fail);
            That(effects == 1 && first.Response.StatusCode == 500 && repeated.Response.StatusCode == 500 && Output(first).SequenceEqual(Output(repeated)),
                "exception/cancellation after side effect is retained as an unknown outcome");
        }
        var outputLimit = new AdminIdempotencyGuard();
        int largeEffects = 0;
        async Task Large(HttpContext context)
        {
            largeEffects++;
            await context.Response.Body.WriteAsync(new byte[1024 * 1024 + 1]);
        }
        var large = Request(); await outputLimit.InvokeAsync(large, Large);
        var largeAgain = Request(); await outputLimit.InvokeAsync(largeAgain, Large);
        That(largeEffects == 1 && large.Response.StatusCode == 500 && largeAgain.Response.StatusCode == 500, "oversized output is bounded and cannot reopen a committed write");
        using var disconnected = new CancellationTokenSource();
        var disconnectGuard = new AdminIdempotencyGuard();
        var disconnectedRequest = Request(); disconnectedRequest.RequestAborted = disconnected.Token;
        int disconnectEffects = 0;
        async Task CommitThenDisconnect(HttpContext context)
        {
            disconnectEffects++;
            disconnected.Cancel();
            await context.Response.WriteAsJsonAsync(new { ok = true });
        }
        try { await disconnectGuard.InvokeAsync(disconnectedRequest, CommitThenDisconnect); }
        catch (OperationCanceledException) { }
        var reconnect = Request(); await disconnectGuard.InvokeAsync(reconnect, CommitThenDisconnect);
        That(disconnectEffects == 1 && reconnect.Response.StatusCode == 200 && reconnect.Response.Headers["X-Idempotency-Replayed"] == "true",
            "client disconnect during execution does not discard a committed response");

        var boundary = GmWebServer.CreateRequestBoundary(23103, true, () => [], gmToken: "test-admin-token");
        var authorized = Request(); authorized.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
        authorized.Request.Headers["X-GM-Token"] = "test-admin-token";
        await boundary(authorized, Write);
        int authorizedWrites = writes;
        var denied = Request(); denied.Connection.RemoteIpAddress = authorized.Connection.RemoteIpAddress;
        await boundary(denied, Write);
        That(denied.Response.StatusCode == 403 && writes == authorizedWrites, "remote authorization is rechecked before any cached replay");
        foreach (string route in new[] { "/api/admin/v1/meta", "/api/admin/v1/dashboard", "/api/admin/v1/accounts", "/api/admin/v1/characters" })
        {
            var read = Request(method: "GET", path: route); read.Connection.RemoteIpAddress = authorized.Connection.RemoteIpAddress;
            await boundary(read, Write);
            That(read.Response.StatusCode == 403 && writes == authorizedWrites, "versioned reads share management authorization");
        }
        var badOrigin = Request(); badOrigin.Request.Headers.Origin = "http://attacker.invalid";
        await boundary(badOrigin, Write);
        That(badOrigin.Response.StatusCode == 403 && writes == authorizedWrites, "Origin validation precedes idempotency");
        foreach (string route in new[] { "/api/invite/claim", "/api/fame/view", "/api/woodpecker/report", "/client/test", "/API/WOODPECKER/GM/session" })
        {
            for (int i = 0; i < 2; i++) await boundary(Request("invalid\tkey", path: route), Write);
        }
        That(writes == authorizedWrites + 10, "player extensions and case aliases never share the management replay cache");

        foreach (bool clientPages in new[] { false, true })
        {
            var isolated = GmWebServer.CreateRequestBoundary(23103, clientPages, () => [], gmToken: "test-admin-token");
            foreach (string route in new[] { "/API/WOODPECKER/GM/session", "/WOODPECKER/GM/review", "/API/V1/ANTI-CHEAT/WOODPECKER-REPORTS/1/review" })
            {
                int before = writes;
                var unauthenticated = Request("alias-retry", path: route);
                unauthenticated.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
                await isolated(unauthenticated, Write);
                That(unauthenticated.Response.StatusCode == 403 && writes == before && unauthenticated.Request.Body.Position == 0 &&
                    !unauthenticated.Response.Headers.ContainsKey("X-Idempotency-Replayed"),
                    "remote alias without GM token is rejected before body/cache access, clientPages=" + clientPages);
                for (int i = 0; i < 2; i++)
                {
                    var localAlias = Request("alias-retry", path: route);
                    await isolated(localAlias, Write);
                    That(localAlias.Response.StatusCode == 201 && writes == before + i + 1 &&
                        !localAlias.Response.Headers.ContainsKey("X-Idempotency-Replayed"),
                        "local Woodpecker alias always reaches downstream session authorization, clientPages=" + clientPages);
                }
                var malformedAlias = Request("invalid\tkey", path: route);
                await isolated(malformedAlias, Write);
                That(malformedAlias.Response.StatusCode == 201 && writes == before + 3,
                    "Woodpecker aliases bypass management key validation even with client pages disabled");
            }
            // Keep the existing case-sensitive /api token-path rule: remote authorization accepts these mixed-case aliases.
            foreach (string route in new[] { "/api/WOODPECKER/GM/session", "/api/V1/ANTI-CHEAT/WOODPECKER-REPORTS/1/review" })
            {
                int before = writes;
                var missingToken = Request("remote-alias", path: route);
                missingToken.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
                await isolated(missingToken, Write);
                That(missingToken.Response.StatusCode == 403 && writes == before && missingToken.Request.Body.Position == 0,
                    "mixed-case alias requires the GM token before downstream authorization");
                for (int i = 0; i < 2; i++)
                {
                    var remoteAlias = Request("remote-alias", path: route);
                    remoteAlias.Connection.RemoteIpAddress = missingToken.Connection.RemoteIpAddress;
                    remoteAlias.Request.Headers["X-GM-Token"] = "test-admin-token";
                    await isolated(remoteAlias, Write);
                    That(remoteAlias.Response.StatusCode == 201 && writes == before + i + 1 &&
                        !remoteAlias.Response.Headers.ContainsKey("X-Idempotency-Replayed"),
                        "authenticated remote alias still runs its own downstream session checks on every request");
                }
            }
            foreach (string route in new[] { "/API/INVITE/claim", "/API/FAME/view", "/API/WOODPECKER/report", "/CLIENT/test",
                "/COMM-HTDOCS/PAY/CLIENT/DNF/api/recharge" })
            {
                int before = writes;
                var playerAlias = Request("invalid\tkey", path: route);
                await isolated(playerAlias, Write);
                That(playerAlias.Response.StatusCode == (clientPages ? 201 : 400) && writes == before + (clientPages ? 1 : 0),
                    "player/recharge aliases are excluded from management idempotency only when clientPages is enabled");
            }
            int priorRejection = writes;
            var wrongPort = Request(path: "/API/WOODPECKER/GM/session");
            wrongPort.Request.Host = new HostString("127.0.0.1", 23104);
            wrongPort.Connection.LocalPort = 23104;
            await isolated(wrongPort, Write);
            var managementOff = GmWebServer.CreateRequestBoundary(0, clientPages, () => [], gmToken: "test-admin-token");
            var disabledPort = Request(path: "/API/WOODPECKER/GM/session");
            await managementOff(disabledPort, Write);
            That(wrongPort.Response.StatusCode == 403 && disabledPort.Response.StatusCode == 404 && writes == priorRejection &&
                wrongPort.Request.Body.Position == 0 && disabledPort.Request.Body.Position == 0,
                "case aliases retain the existing management-port isolation and disabled-port rejection");
        }
    }
}
