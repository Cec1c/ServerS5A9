using DfoServer.Game.Activeness;
using DfoServer.Network.Builders;
using DfoServer.Network.Builders.Inventory;
using DfoServer.Network.Protocol;

namespace DfoServer.Network.Handlers;

internal sealed class ActivenessHandler(IActivityStore store) : IGameCommandModule
{
    public void Register(GameCommandRegistry commands) =>
        commands.RegisterPrivate(0x7f01, Handle, nameof(ActivenessHandler));

    async Task<CommandResult> Handle(GameConnectionContext context, Packet packet)
    {
        if (packet.Kind != 1 || !ActivityWire.TryRead(packet.Body, out var q)) return CommandResult.Handled;
        var result = context.Session.Activeness(store, q);
        bool Current() => context.Session.CanPublishActiveness(result);
        if (result.Wallet != null)
        {
            await context.Notify(NotiPacketType.CERA, CurrencyPackets.Cera(result.Wallet), "activeness_wallet", Current);
            await context.Notify(NotiPacketType.MAILBOX_ALARM, MailboxPackets.Alarm(), "activeness_mail", Current);
        }
        await context.Sender.Send(0, ActivityWire.Opcode, ActivityWire.Encode(result.View, result.Character,
            result.Generation, q.Nonce, result.Status), "activeness_snapshot", Current);
        return CommandResult.Handled;
    }
}
