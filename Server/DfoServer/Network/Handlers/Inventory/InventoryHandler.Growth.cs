using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.Game.Session;
using DfoServer.Network.Builders.Inventory;
using DfoServer.Network.Protocol;

namespace DfoServer.Network.Handlers.Inventory;

internal sealed partial class InventoryHandler
{
    async Task<bool> OpenGrowth(GameConnectionContext context, InventoryMoveRequest request)
    {
        if (growth is null || request.Source.List != InventoryListType.Main ||
            (byte)request.Destination.List is not (3 or 17)) return false;
        var session = context.Session;
        var capture = context.Owner.Execute(() => (session.Selected, session.SelectionEpoch, session.Phase, session.Ready));
        var character = capture.Selected;
        if (character?.Inventory.Find(request.Source) is not { } ticket || !GrowthTicketService.IsTicket(ticket.Core.ItemId))
            return false;
        context.Owner.Execute(() => { session.GrowthSelection = null; return true; });
        GrowthPreview? view = null;
        if (capture.Ready && capture.Phase == SessionPhase.Town && !context.BlocksTownActions &&
            request.SourceItemId == ticket.Core.ItemId && request.Actor is -1 or 0 && request.Flag0 == 0 && request.Flag1 == 0)
        {
            try { view = growth.Open(character, ticket, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
            catch (Exception e) when (GrowthTicketService.ResourceError(e)) { }
        }
        bool Current() => context.Owner.Execute(() => session.SelectionEpoch == capture.SelectionEpoch &&
            ReferenceEquals(session.Selected, character) && session.Phase == capture.Phase && session.Ready == capture.Ready);
        if (!context.Owner.Execute(() =>
        {
            if (session.SelectionEpoch != capture.SelectionEpoch || !ReferenceEquals(session.Selected, character) ||
                session.Phase != capture.Phase || session.Ready != capture.Ready) return false;
            if (view is not null) session.GrowthSelection = (capture.SelectionEpoch, view);
            return true;
        })) return true;
        // 95 的成功 ACK19 会按两格穿脱，即使数量为零。失败分支 02373B3B 对 0xB4 跳过提示，
        // 再按请求的两个列表收尾；随后 GTS1 才能在原背包格找到券并启动原生选择器。
        var ack = InventoryResult.Reject(0x00B4);
        await context.Reply(CmdPacketType.MOVE_ITEMSPACE, InventoryPackets.Move(request, ack), "growth_open_move", Current);
        await context.Notify((NotiPacketType)GameCommandRegistry.GrowthConfirm,
            GrowthWire.Response((ushort)(view is null ? 1 : 0), character.Id, view), "growth_preview", Current);
        return true;
    }

    async Task<CommandResult> ConfirmGrowth(GameConnectionContext context, Packet packet)
    {
        var session = context.Session;
        if (packet.Kind != 1 || growth is null) return CommandResult.Handled;
        short slot = -1;
        var consumed = context.Owner.Execute(() =>
        {
            var current = session.GrowthSelection;
            if (current is not { } selection || !GrowthWire.TryConfirm(packet.Body, selection.Preview, out slot))
                return null;
            session.GrowthSelection = null;
            return current;
        });
        if (consumed is not { } pending) return CommandResult.Handled;
        InventoryResult result;
        try
        {
            result = session.ConfirmGrowth(pending.Epoch, pending.Preview, slot, growth, () => !context.BlocksTownActions);
        }
        catch (System.Data.Common.DbException error)
        {
            // 库存事务已退出，预览已消费。旧 nonce 不进入连接层的整包忙锁重试。
            log?.Write("growth_commit_failed", new { Connection = context.Id, Error = error.ErrorCode });
            result = InventoryResult.Reject(2);
        }
        if (result.Accepted) await projection.RefreshAsync(context, result, refreshEquipment: false);
        var character = pending.Preview.CharacterId;
        bool Current() => result.Receipt is { } receipt ? session.CanPublishInventory(receipt) :
            context.Owner.Execute(() => session.SelectionEpoch == pending.Epoch && session.Selected?.Id == character);
        await context.Notify((NotiPacketType)GameCommandRegistry.GrowthConfirm,
            GrowthWire.Response((ushort)(result.Accepted ? 3 : 2), character), "growth_result", Current);
        return CommandResult.Handled;
    }
}
