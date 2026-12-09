using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Woodpecker;

namespace DfoServer.Game.Session;

internal sealed partial class GameSession
{
    internal Func<string>? WoodpeckerMenuIssuer { private get; set; }
    internal string IssueWoodpeckerMenuTicket() => WoodpeckerMenuIssuer?.Invoke() ?? throw WoodpeckerError.Login();

    // 由这条游戏连接提供命令闸门和已提交金币的原生投递。
    internal Func<Func<InventoryResult>, Task>? WoodpeckerCommand { private get; set; }

    internal WoodpeckerPlayer BindWoodpecker() =>
        WithWoodpeckerOwner(() =>
        {
            if (!Ready || Selected is null || Identity is null ||
                Identity.AccountId != owner.Account) throw WoodpeckerError.Login();
            return new WoodpeckerPlayer(owner.Account, Identity.AuthGeneration, Selected.Id, owner.Generation, SelectionEpoch);
        });

    internal T WithWoodpecker<T>(WoodpeckerPlayer player, Func<Character,T> operation) =>
        WithWoodpeckerOwner(() =>
        {
            if (!Ready || Selected?.Id != player.Id || owner.Generation != player.Generation ||
                SelectionEpoch != player.Epoch || owner.Account != player.Account || Identity?.AuthGeneration != player.AuthRevision)
                throw WoodpeckerError.Login();
            return operation(Selected);
        });

    T WithWoodpeckerOwner<T>(Func<T> operation)
    {
        try { return owner.Execute(operation); }
        catch (InvalidOperationException) when (!owner.IsCurrent) { throw WoodpeckerError.Login(); }
    }

    internal async Task<WoodpeckerReportResult> SubmitWoodpecker(WoodpeckerPlayer player, Func<Character,WoodpeckerReportResult> submit)
    {
        var command = WoodpeckerCommand ?? throw new WoodpeckerError(503,"游戏连接尚未就绪");
        WoodpeckerReportResult? result = null;
        try
        {
            await command(() => WithWoodpecker(player, before =>
            {
                if (pendingRental is not null || pendingConsumableUse is not null || HasPendingFormalCard || HasPendingTownQuestCommit ||
                    formalDungeon?.HasPendingFatigue == true || formalDungeon?.Run.HasPendingDeath == true || formalDungeon?.Run.HasPendingSettlement == true ||
                    formalDungeon?.Ground.HasPendingOperation == true || formalDungeon?.PendingTutorialClear is not null ||
                    formalDungeon?.PendingInventoryDiscard is not null || pendingQuestCompletion is not null ||
                    pendingQuestLifecycle is not null || HasPendingQuestScene || HasUncommittedQuestQuickClear)
                    throw new WoodpeckerError(409,"角色正在结算，请稍后重试");
                result = submit(before);
                var after = before with { Revision = checked(before.Revision+1), Inventory = before.Inventory with { Gold = result.Gold } };
                Selected = after;
                return new InventoryResult(true, 0, new(before.Inventory,after.Inventory,"woodpecker_report_fee"))
                {
                    Receipt = new(after,owner.Generation,SelectionEpoch) { Phase=Phase, DungeonIdentity=formalDungeon?.Run.Snapshot.Identity }
                };
            }));
        }
        catch (Exception e) when (result is not null && e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // 断线发生在扣款和举报已提交之后。下次选角从持久余额恢复。
        }
        return result ?? throw new WoodpeckerError(409,"游戏连接忙，请稍后重试");
    }
}
