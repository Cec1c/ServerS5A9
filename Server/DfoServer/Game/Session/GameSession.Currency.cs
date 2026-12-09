using DfoServer.Game.Characters;
using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Services;

namespace DfoServer.Game.Session;

internal sealed partial class GameSession
{
    public Character SetCharacterGold(string name, uint amount) => owner.Execute(() =>
    {
        if (pendingRental is not null)
            throw new InvalidOperationException("租赁结果待确认，须恢复原提交或重新选角");
        if (HasPendingFormalCard && string.Equals(Selected?.Name, name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("翻牌结果待确认，不能覆盖当前角色金币");
        if (HasPendingTownQuestCommit && string.Equals(Selected?.Name, name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("任务结果待确认，不能覆盖当前角色金币");
        var current = Selected is { } selected && string.Equals(selected.Name, name, StringComparison.OrdinalIgnoreCase) ? selected :
            repository.LoadCharacter(owner, repository.ListRoster(owner).SingleOrDefault(row =>
                string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))?.Slot ?? throw new InvalidDataException("角色不存在"));
        var result = CurrencyService.SetGold(current, amount);
        if (!result.Accepted)
            throw new InvalidDataException("金币金额越界");
        var updated = InventoryService.Commit(repository, owner, current, result);
        // 与进度编辑一致，提交后安装在线快照，客户端等再次选角刷新。
        if (Selected?.Id == updated.Id)
            Selected = updated;
        return updated;
    });

    public Character AdjustCharacterGold(string name, string op, long amount) => owner.Execute(() =>
    {
        if (pendingRental is not null)
            throw new InvalidOperationException("租赁结果待确认，须恢复原提交或重新选角");
        if (HasPendingFormalCard && string.Equals(Selected?.Name, name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("翻牌结果待确认，不能覆盖当前角色金币");
        if (HasPendingTownQuestCommit && string.Equals(Selected?.Name, name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("任务结果待确认，不能覆盖当前角色金币");
        var current = Selected is { } selected && string.Equals(selected.Name, name, StringComparison.OrdinalIgnoreCase) ? selected :
            repository.LoadCharacter(owner, repository.ListRoster(owner).SingleOrDefault(row =>
                string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))?.Slot ?? throw new InvalidDataException("角色不存在"));
        long target = op switch
        {
            "set" => amount,
            "add" => (long)current.Inventory.Gold + amount,
            "sub" => (long)current.Inventory.Gold - amount,
            _ => throw new InvalidDataException("金币操作须为 set、add 或 sub")
        };
        if (target is < 0 or > int.MaxValue)
            throw new InvalidDataException("金币调整后金额越界（范围 0–2147483647）");
        var result = CurrencyService.SetGold(current, (uint)target);
        if (!result.Accepted)
            throw new InvalidDataException("金币金额越界");
        var updated = InventoryService.Commit(repository, owner, current, result);
        if (Selected?.Id == updated.Id)
            Selected = updated;
        return updated;
    });

    public long SetAccountContract(string? name, int contractType, long expires) => owner.Execute(() =>
    {
        long result = repository.SetAccountContract(owner, name ?? Selected?.Name, contractType, expires);
        if (Selected is { } current)
            Selected = repository.LoadCharacter(owner, current.Slot);
        return result;
    });
}
