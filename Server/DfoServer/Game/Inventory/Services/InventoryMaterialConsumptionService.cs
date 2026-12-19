using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;
using System.Collections.Immutable;

namespace DfoServer.Game.Inventory.Services;

internal static class InventoryMaterialConsumptionService
{
    // 旧活动票的兼容上限和清除期限的历史值均视同长期票。仅使用发放时冻结的实例期限。
    internal static int ExpiryOrder(InventoryItem item) =>
        item.Core.ExpireTime is > 0 and < ItemExpiration.MaximumUnixTime ? item.Core.ExpireTime : int.MaxValue;

    public static InventoryResult Plan(InventorySnapshot before, IReadOnlyList<ItemMaterialCost> costs, EpicPieceCatalog pieces,
        DateTimeOffset utcNow, int multiplier = 1, IReadOnlyCollection<int>? earliestExpiryFirst = null)
    {
        if (multiplier <= 0)
            return InventoryResult.Reject();
        var totals = new Dictionary<int, int>();
        foreach (var cost in costs)
        {
            long count = (long)cost.Count * multiplier + totals.GetValueOrDefault(cost.ItemId);
            if (cost.ItemId <= 0 || cost.Count <= 0 || count > int.MaxValue)
                return InventoryResult.Reject();
            totals[cost.ItemId] = (int)count;
        }

        var after = before;
        Dictionary<int, List<int>>? candidates = null;
        InventoryItem?[]? planned = null;
        foreach (var (itemId, count) in totals)
        {
            if (pieces.ByPiece.TryGetValue(itemId, out var piece))
            {
                after.EpicPieces.Validate(pieces);
                int balance = after.EpicPieces.Get(piece.Index);
                if (balance < count)
                    return InventoryResult.Reject();
                after = after with { EpicPieces = after.EpicPieces.Set(pieces, piece.Index, balance - count) };
            }
            else if (after.AccountWallet.Materials.TryGetValue(itemId, out var material))
            {
                if (material.Balance < count) return InventoryResult.Reject();
                after = after with { AccountWallet = after.AccountWallet.SetMaterial(itemId, material with { Balance = material.Balance - count }) };
            }
            else if (CurrencyWallet.RewardKind(itemId) is { } currency)
            {
                var spent = CurrencyService.Spend(after, currency, count);
                if (!spent.Accepted)
                    return InventoryResult.Reject();
                after = spent.Plan!.After;
            }
            else
            {
                if (candidates is null)
                {
                    candidates = [];
                    for (int index = 0; index < before.Items.Length; index++)
                    {
                        var item = before.Items[index];
                        if (item.Position.List is not (InventoryListType.Main or InventoryListType.AccountCommon) ||
                            !totals.ContainsKey(item.Core.ItemId) ||
                            item.Core.EquipmentLockId != 0 || item.Core.IsExpired(utcNow.ToUnixTimeSeconds()))
                            continue;
                        if (!candidates.TryGetValue(item.Core.ItemId, out var indexes))
                            candidates.Add(item.Core.ItemId, indexes = []);
                        indexes.Add(index);
                    }
                    foreach (var (id, indexes) in candidates)
                    {
                        bool timed = earliestExpiryFirst?.Contains(id) == true;
                        indexes.Sort((left, right) =>
                        {
                            if (timed)
                            {
                                int expiry = ExpiryOrder(before.Items[left]).CompareTo(ExpiryOrder(before.Items[right]));
                                if (expiry != 0) return expiry;
                            }
                            var first = before.Items[left].Position;
                            var second = before.Items[right].Position;
                            // 旧Main先于公共容器，两类内部均按槽位稳定消费，不迁移原实例。
                            int byList = ((byte)first.List).CompareTo((byte)second.List);
                            return byList != 0 ? byList : first.Index.CompareTo(second.Index);
                        });
                    }
                    planned = before.Items.Select(item => (InventoryItem?)item).ToArray();
                }
                int remaining = count;
                if (!candidates.TryGetValue(itemId, out var available))
                    return InventoryResult.Reject();
                foreach (int index in available)
                {
                    var item = before.Items[index];
                    int consumed = Math.Min(remaining, item.Core.Count);
                    if (consumed == 0)
                        break;
                    if (!InventoryDeleteService.TryDelete(item, item.Core.Value, consumed, out var replacement, includeAccountCommon: true))
                        return InventoryResult.Reject();
                    planned![index] = replacement;
                    remaining -= consumed;
                }
                if (remaining != 0)
                    return InventoryResult.Reject();
            }
        }
        if (planned is not null)
            after = after with { Items = planned.OfType<InventoryItem>().ToImmutableArray() };
        return new(true, 0, new(before, after, "material_consume"));
    }
}
