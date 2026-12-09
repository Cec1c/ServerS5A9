using System.Data.Common;
using System.Net;
using System.Security.Cryptography;
using DfoServer.Game.Auth;
using DfoServer.Game.Invite;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Items;
using DfoServer.Network.Invite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DfoServer.Infrastructure;

internal static class InviteRuntime
{
    internal static InviteService CreateService(IInviteStore store, ItemCatalog items, OnlineSessionDirectory online,
        ServerLog log, TimeProvider? clock)
    {
        var signer = new InviteToken(RandomNumberGenerator.GetBytes(32));
        void Report(string reason) => log.Write("invite_failed", new { Reason = reason });
        var service = new InviteService(store, signer, items.Get, online, clock, Report);
        online.InviteMenuIssuer = service.IssueForMenu;
        return service;
    }

    internal static Func<CancellationToken,Task>? Create(IInviteStore store, ItemCatalog items, OnlineSessionDirectory online,
        AuthenticationService auth, ServerLog log, TimeProvider? clock, string? setting, Func<System.Data.Common.DbConnection> openStats,
        Network.Management.WoodpeckerWebEndpoints? woodpecker)
    {
        if (string.IsNullOrWhiteSpace(setting)) return null;
        if (!Uri.TryCreate(setting,UriKind.Absolute,out var address) || !IPAddress.TryParse(address.DnsSafeHost,out var ip) ||
            address.AbsolutePath != "/" || address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0 ||
            address.Port is < 1 or > 65535 || !(address.Scheme == "https" || address.Scheme == "http" && IPAddress.IsLoopback(ip)))
            throw new InvalidDataException("DFO_INVITE_LISTEN 需要 HTTPS 的 IP 监听地址；本机回环也可使用 HTTP。");
        var signer = new InviteToken(RandomNumberGenerator.GetBytes(32));
        void Report(string reason) => log.Write("invite_failed",new { Reason = reason });
        var service = new InviteService(store,signer,items.Get,online,clock,Report);
        online.InviteMenuIssuer = service.IssueForMenu;
        return async stop =>
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(server =>
            {
                server.AddServerHeader = false;
                server.Limits.MaxRequestBodySize = 4096;
                server.Listen(ip,address.Port,listener => { if (address.Scheme == "https") listener.UseHttps(); });
            });
            await using var app = builder.Build();
            woodpecker?.Map(app, address, auth);
            woodpecker?.MapLocalStats(app, openStats);
            InviteEndpoints.Map(app,service,auth,Report);
            await app.StartAsync(stop);
            log.Write("startup",new { Stage="Invite HTTP", State="ready", Port=address.Port });
            await app.WaitForShutdownAsync(stop);
        };
    }
}
