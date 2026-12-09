using System.Collections.Immutable;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Dungeons;

internal sealed record SkyPickupEntitlement(ImmutableArray<int> TemplateIds, long? ExpiresAtUnixSeconds)
{
    // 输入是当前角色已提交的库存；ID取真实模板，外观覆盖和背包内的装扮不参与。
    public static SkyPickupEntitlement? Evaluate(InventorySnapshot inventory, ItemCatalog items, DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds();
        long? earliestExpiry = null;
        int[] ids = new int[8];
        int found = 0;
        foreach (var worn in inventory.Items)
        {
            int slot = worn.Position.Index;
            if (worn.Position.List != InventoryListType.Equipment || slot is < 0 or >= 8)
                continue;
            if (ids[slot] != 0 || worn.Core.Kind != ItemKind.Avatar || worn.Core.ItemId <= 0 ||
                worn.Uid <= 0 || worn.Core.Value != worn.Uid || worn.Avatar is null ||
                worn.ExpireTime < 0 || worn.IsExpired(seconds))
                return null;

            ItemTemplate template;
            try { template = items.Get(worn.Core.ItemId); }
            catch (Exception error) when (error is InvalidDataException or IOException or KeyNotFoundException or OverflowException or FormatException)
            {
                return null;
            }
            if (template.Kind != ItemKind.Avatar || template.EquipmentSlot != slot || !template.RareSkyPart)
                return null;
            ids[slot] = template.Id;
            found++;
            if (worn.ExpireTime > 0 && (earliestExpiry is null || worn.ExpireTime < earliestExpiry))
                earliestExpiry = worn.ExpireTime;
        }
        return found == 8 ? new([.. ids], earliestExpiry) : null;
    }
}
