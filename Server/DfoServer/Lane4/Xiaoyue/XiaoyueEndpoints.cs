using System.Runtime.CompilerServices;
using DfoServer.Game.Session;
using DfoServer.Network;
using DfoServer.Network.Protocol;

namespace DfoServer.Xiaoyue;

// Compiled in DfoServer so the adapter uses the authenticated owner and existing send pump.
internal sealed class XiaoyueEndpoints(XiaoyueService service) : IGameCommandModule
{
    readonly ConditionalWeakTable<GameConnectionContext,StatsConnection> connections=new();
    public void Register(GameCommandRegistry commands) =>
        commands.RegisterPrivate(StatsWire.Opcode,Handle,nameof(XiaoyueEndpoints),UserStateRequirement.WorldReady);

    internal Task<CommandResult> Handle(GameConnectionContext context,Packet packet)
    {
        if(StatsWire.TryRequest(packet.Kind,packet.Opcode,packet.Body,out var request))
        {
            var identity=context.Owner.Execute<StatsIdentity?>(() =>
                context.Session.Ready && context.Session.Identity?.AccountId==context.Owner.Account &&
                context.Session.Selected is { } ch ?
                new(context.Owner.Account,ch.Id,context.Owner.Generation,context.Session.SelectionEpoch):null);
            if(identity is not null)
            {
                bool Current()
                {
                    if(context.Stop.IsCancellationRequested) return false;
                    try
                    {
                        return context.Owner.Execute(()=>context.Session.Ready && context.Session.Selected?.Id==identity.CharacterId &&
                            context.Session.SelectionEpoch==identity.SelectionEpoch && context.Owner.Generation==identity.OwnerGeneration);
                    }
                    catch(InvalidOperationException){return false;}
                    catch(OperationCanceledException){return false;}
                }
                _=service.HandleAsync(connections.GetOrCreateValue(context),request,identity,Current,
                    (body,guard)=>context.Sender.TryPostXiaoyue(StatsWire.Opcode,body,guard),context.Stop);
            }
        }
        return Task.FromResult(CommandResult.Handled);
    }
}
