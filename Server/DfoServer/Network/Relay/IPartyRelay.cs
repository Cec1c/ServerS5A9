using System.Net;
using DfoServer.Game.Party;
using DfoServer.Infrastructure;

namespace DfoServer.Network.Relay;

// 组队 UDP 中继运行模式：InProcess 为主进程内置实现（默认/一键回滚），Sidecar 为外部独立 Rust 边车进程。
internal enum PartyRelayMode : byte
{
    InProcess = 0,
    Sidecar = 1
}

internal interface IPartyRelay : IDisposable
{
    int BasePort { get; }
    int PoolSize { get; }
    int BoundPorts { get; }
    string Describe { get; }
    void Observe(ushort actor, IPAddress peer);
    PartyEndpointRow[] Rewrite(PartyRelayGroup group, PartyEndpointRow[] rows, IPAddress? connectionAddress);
    PartyEndpointRow[] Rewrite(PartyRelayGroup group, ushort recipientActor, PartyEndpointRow[] rows, IPAddress? connectionAddress);
    void Release(PartyRelayGroup group, IReadOnlyList<ushort> actors);
    void Release(PartyRelayGroup group, ushort actor);
    void FlushStats();
}

internal static class PartyRelayFactory
{
    internal static IPartyRelay? Start(ServerOptions options, ServerLog log, IPAddress? bindAddress = null,
        TimeProvider? time = null)
    {
        if (!options.PartyRelayEnabled)
        {
            log.Write("party_relay_bound", new
            {
                State = "disabled",
                Reason = "configuration",
                Mode = options.PartyRelayMode.ToString().ToLowerInvariant(),
                options.PartyRelayBasePort,
                options.PartyRelayPoolSize
            });
            return null;
        }
        return options.PartyRelayMode switch
        {
            PartyRelayMode.Sidecar => SidecarPartyRelayClient.Start(options, log),
            _ => PartyRelayService.Start(options, log, bindAddress, time)
        };
    }
}
