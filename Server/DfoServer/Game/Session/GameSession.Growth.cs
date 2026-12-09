using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;

namespace DfoServer.Game.Session;

internal sealed partial class GameSession
{
    // 此状态由本连接的命令门禁串行读写。SelectionEpoch 使同一角色重选后的确认失效。
    internal (long Epoch, GrowthPreview Preview)? GrowthSelection { get; set; }

    internal InventoryResult ConfirmGrowth(long epoch, GrowthPreview preview, short slot, GrowthTicketService service,
        Func<bool> activityAllows) => PlanAndCommitInventory(character =>
    {
        try { return service.Apply(character, preview, slot, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
        catch (Exception e) when (GrowthTicketService.ResourceError(e)) { return InventoryResult.Reject(2); }
    }, 2, requireTown: true, allowSettlement: false, additionalGuard: () =>
        SelectionEpoch == epoch && Selected?.Id == preview.CharacterId && activityAllows() &&
        DateTimeOffset.UtcNow.ToUnixTimeSeconds() < preview.Until);
}
