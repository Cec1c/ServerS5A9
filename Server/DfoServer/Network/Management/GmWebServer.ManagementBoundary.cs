using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace DfoServer.Network.Management;

internal static partial class GmWebServer
{
    // 与真实路由共用此委托；网卡快照只在装配时读取，不在请求中枚举或解析域名。
    // gmToken 为空时保持“管理路由仅接受本机来源”的原行为；配置令牌后 /gm/* 与 /api/* 允许远端凭令牌访问，
    // 本机来源仍免令牌，Host 端口、Origin 同源与 X-GM-Request 检查不变。
    internal static Func<HttpContext, RequestDelegate, Task> CreateRequestBoundary(int managementPort, bool clientPages,
        Func<IEnumerable<IPAddress>>? localAddresses = null, Action<string>? reportSnapshotFailure = null, string? gmToken = null)
    {
        var local = new HashSet<IPAddress>();
        if (managementPort != 0)
        {
            try
            {
                local = (localAddresses?.Invoke() ?? NetworkInterface.GetAllNetworkInterfaces()
                    .SelectMany(network => network.GetIPProperties().UnicastAddresses).Select(item => item.Address))
                    .Select(NormalizeAddress).Where(address => (address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                        && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any)).ToHashSet();
            }
            catch (Exception error) when (error is NetworkInformationException or SocketException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                (reportSnapshotFailure ?? Console.Error.WriteLine)("[WARN] [gm_local_addresses_failed] Local interface snapshot unavailable; "
                    + "only loopback and the actual local endpoint remain allowed. " + error.GetType().Name + ": " + error.Message);
            }
        }
        bool tokenGate = !string.IsNullOrEmpty(gmToken);
        var idempotency = new AdminIdempotencyGuard();
        return async (context, next) =>
        {
            string host = context.Request.Host.Host;
            var peer = context.Connection.RemoteIpAddress is { } remote ? NormalizeAddress(remote) : null;
            var listener = context.Connection.LocalIpAddress is { } endpoint ? NormalizeAddress(endpoint) : null;
            bool loopback = peer is not null && IPAddress.IsLoopback(peer);
            bool localhost = loopback && string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);
            bool listenerHost = IPAddress.TryParse(host, out var address) && NormalizeAddress(address).Equals(listener);
            bool recharge = context.Request.Path.StartsWithSegments(RechargeRoot.TrimEnd('/'), StringComparison.Ordinal);
            var reqPath = context.Request.Path;
            bool woodpeckerGmPath = reqPath.StartsWithSegments("/woodpecker/gm", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/api/woodpecker/gm", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/api/v1/anti-cheat/woodpecker-reports", StringComparison.Ordinal);
            bool playerExtensionPath = clientPages && !woodpeckerGmPath && (
                reqPath.StartsWithSegments("/fame-rank", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/api/fame", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/invite", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/api/invite", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/woodpecker", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/api/woodpecker", StringComparison.Ordinal) ||
                reqPath.StartsWithSegments("/local/player-stats", StringComparison.Ordinal));
            bool clientPath = clientPages && (reqPath.StartsWithSegments("/client", StringComparison.Ordinal) ||
                recharge || reqPath == "/favicon.ico" || playerExtensionPath);
            // 公网客户端的 Host 是公网 IP 或域名（NAT 部署时与网卡地址不同），令牌模式或玩家内嵌网页只要求 Host 端口等于真实监听端口。
            bool portMatches = (context.Request.Host.Port ?? 80) == context.Connection.LocalPort;
            bool tokenHost = (tokenGate || clientPath || woodpeckerGmPath) && portMatches;
            if (!localhost && !listenerHost && !tokenHost)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Content-Security-Policy"] = clientPath || woodpeckerGmPath
                ? "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'"
                : "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            if (!clientPath && !woodpeckerGmPath)
            {
                if (managementPort == 0)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                if (context.Connection.LocalPort != managementPort || !portMatches)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                bool sameMachine = peer is not null && listener is not null && (loopback || peer.Equals(listener) || local.Contains(peer));
                bool tokenPath = reqPath.StartsWithSegments("/gm", StringComparison.Ordinal) ||
                    reqPath.StartsWithSegments("/api", StringComparison.Ordinal);
                if (!sameMachine && (!tokenGate || !tokenPath))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                if (!sameMachine)
                {
                    switch (Authorize(context, gmToken!))
                    {
                        case TokenGate.Redirected: return;
                        case TokenGate.Denied:
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            return;
                    }
                }
            }
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                // 保留充值票据、几何只读POST及玩家扩展页（各自有签名票据/Cookie/同源校验）的原合同；管理来源不能由这些请求头替代证明。
                string? origin = context.Request.Headers.Origin;
                bool geometryQuery = clientPages && HttpMethods.IsPost(context.Request.Method) && reqPath == GeometryBatchRoute;
                bool extensionPost = playerExtensionPath || (woodpeckerGmPath && context.Request.Headers["X-Woodpecker-Request"] == "1");
                if ((!geometryQuery && !extensionPost && context.Request.Headers[recharge ? "X-Recharge-Request" : "X-GM-Request"] != "1") ||
                    origin is not null && origin != "http://" + context.Request.Host.Value)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
            }
            // Player extensions and Woodpecker use their own ticket/session authorization inside their endpoints.
            // Only the management writes authorized above participate in this cache.
            if (!clientPath && !woodpeckerGmPath && !HasIndependentWebAuthorization(reqPath, clientPages))
                await idempotency.InvokeAsync(context, next);
            else
                await next(context);
        };
    }

    enum TokenGate { Allowed, Redirected, Denied }

    // ASP.NET route matching ignores case. Exclude aliases as well, without changing the existing boundary's access rules.
    // These endpoints authenticate downstream and must never replay before their own ticket/session checks.
    static readonly string[] WoodpeckerGmRoots = ["/woodpecker/gm", "/api/woodpecker/gm", "/api/v1/anti-cheat/woodpecker-reports"];
    static readonly string[] ClientExtensionRoots = ["/client", RechargeRoot.TrimEnd('/'), "/fame-rank", "/api/fame", "/invite", "/api/invite",
        "/woodpecker", "/api/woodpecker", "/local/player-stats"];
    static bool HasIndependentWebAuthorization(PathString path, bool clientPages) =>
        WoodpeckerGmRoots.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)) ||
        clientPages && ClientExtensionRoots.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));

    // 令牌门：请求头 X-GM-Token 或 Cookie 直接放行；GET 的查询串 k 校验通过后种 HttpOnly 同站 Cookie 并 302 去掉 k。
    static TokenGate Authorize(HttpContext context, string expected)
    {
        if (TokenMatches(expected, context.Request.Headers["X-GM-Token"].ToString()) ||
            TokenMatches(expected, context.Request.Cookies["gm_token"]))
            return TokenGate.Allowed;
        if (!HttpMethods.IsGet(context.Request.Method) || !context.Request.Query.TryGetValue("k", out var values) ||
            !TokenMatches(expected, values.ToString()))
            return TokenGate.Denied;
        var remaining = new List<KeyValuePair<string, string?>>();
        foreach (var (name, items) in context.Request.Query)
        {
            if (name == "k") continue;
            foreach (string? value in items) remaining.Add(new(name, value));
        }
        context.Response.Headers.SetCookie = "gm_token=" + expected + "; HttpOnly; SameSite=Strict; Path=/";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Redirect(context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() +
            QueryString.Create(remaining).ToUriComponent(), permanent: false);
        return TokenGate.Redirected;
    }

    // 常量时间比较：先各自 SHA-256 成定长摘要，避免按字节时序泄露令牌。
    static bool TokenMatches(string expected, string? presented) =>
        !string.IsNullOrEmpty(presented) && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(presented)));

    private static IPAddress NormalizeAddress(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
