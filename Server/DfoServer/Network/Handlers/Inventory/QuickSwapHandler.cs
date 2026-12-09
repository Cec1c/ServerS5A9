using DfoServer.Game.Characters;
using DfoServer.Game.Inventory;
using DfoServer.Game.Dungeons;
using DfoServer.GameWorld.Items;
using DfoServer.Game.Session;
using DfoServer.Network.Builders;
using DfoServer.Network.Builders.Inventory;
using DfoServer.Network.Handlers;
using DfoServer.Network.Protocol;

namespace DfoServer.Network.Handlers.Inventory;

internal sealed class QuickSwapHandler(IQuickSwapStore store, TimeProvider clock, FameHandler fame, ItemCatalog items) : IGameCommandModule
{
    public void Register(GameCommandRegistry commands) =>
        commands.RegisterPrivate(QuickSwapRequest.Opcode, Handle, nameof(QuickSwapHandler), UserStateRequirement.WorldReady);

    async Task<CommandResult> Handle(GameConnectionContext context, Packet packet)
    {
        if (packet.Kind != 1) return CommandResult.Unhandled;
        if (FamePackets.TryQuery(packet.Body, out ushort target))
            return await fame.Snapshot(context, packet, target);
        if (QuickSwapRequest.Parse(packet.Body) is not { } request)
            return CommandResult.Unhandled;
        var session = context.Session;
        var owner = context.Owner;
        var state = owner.Execute(() => (Character: session.Selected, Epoch: session.SelectionEpoch, Phase: session.Phase,
            Run: session.DungeonSnapshot?.Identity,
            SaveAllowed: session.Phase == SessionPhase.Town && !context.BlocksTownActions));
        if (state.Character is not Character character) return CommandResult.Unhandled;
        var at = clock.GetUtcNow();
        long now = at.ToUnixTimeSeconds();
        var captured = request.Action == 1 && state.SaveAllowed ? QuickSwapPackets.Capture(character.Inventory, now) : null;
        bool Current() => session.Ready && state.Epoch == session.SelectionEpoch &&
            state.Phase == session.Phase && state.Run == session.DungeonSnapshot?.Identity && ReferenceEquals(character, session.Selected);
        var profiles = owner.Execute(() =>
        {
            if (!Current() || captured is not null && context.BlocksTownActions) return null;
            return store.QuickSwap(owner, character, request, captured);
        });
        if (profiles is not null)
        {
            byte[] body = QuickSwapPackets.Reply(request, character.Id, profiles, character.Inventory, now, state.SaveAllowed);
            QuickSwapPackets.WriteActor(body, character, state.Run?.TaskAttempt);
            var sky = SkyPickupEntitlement.Evaluate(character.Inventory, items, at);
            fame.WriteScore(body, character, at, Current);
            SkyPickupSelfSnapshot.TryWrite(body, character.Id, sky, clock.GetUtcNow().ToUnixTimeSeconds());
            await context.Notify((NotiPacketType)QuickSwapRequest.Opcode, body, "quick_swap_snapshot", () => owner.Execute(Current));
        }
        return CommandResult.Handled;
    }
}
