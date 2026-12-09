using System.Collections.Concurrent;
using DfoServer.Game.Characters;
using DfoServer.Game.CollectBox;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Fame;

internal sealed class Fame95Adapter(ItemCatalog items, CollectBoxCatalog boxes, Func<string,int> readPartSet,
    IReadOnlyDictionary<int,string> equipment, IReadOnlyDictionary<int,string> stackable, FameRules rules)
{
    readonly ConcurrentDictionary<int,int> setIds = new();

    ItemTemplate? Template(int id) => id > 0 && items.Contains(id) ? items.Get(id) : null;

    int ReadSet(int id)
    {
        if (!equipment.TryGetValue(id, out var path)) return 0;
        return Math.Max(0, readPartSet("equipment/" + path));
    }

    FameEnchant Enchant(ItemCore core) => core.EnchantCardId <= 0 ? default :
        new(core.EnchantCardId, Template(core.EnchantCardId)?.Rarity ?? 2, core.EnchantUpgrade);

    FameStone Emblem(int id)
    {
        if (id <= 0) return default;
        var meta = Template(id);
        bool platinum = meta?.EmblemTargetSockets == 16 ||
            (stackable.TryGetValue(id,out var path) && path.Contains("platinum",StringComparison.OrdinalIgnoreCase));
        return new(id,meta?.Rarity ?? 2,platinum);
    }

    FameEquipment Gear(int slot, ItemCore core, ItemTemplate? meta)
    {
        bool title = slot == 13, weapon = slot == 12;
        var emblems = new List<FameStone>(2);
        if (core.EmblemSocketCount >= 1) emblems.Add(Emblem(core.Emblem1));
        if (core.EmblemSocketCount >= 2) emblems.Add(Emblem(core.Emblem2));
        return new(core.ItemId,meta?.Rarity ?? 2,meta?.MinimumLevel ?? 0,meta?.Grade ?? 0,
            !title && meta is not null ? setIds.GetOrAdd(core.ItemId,ReadSet) : 0,weapon,title,
            title ? 0 : core.Upgrade, !title && core.AmplifyType is >= 1 and <= 4,
            weapon ? core.GenuineUpgrade : 0, Enchant(core),emblems);
    }

    FameAvatar Avatar(int slot, InventoryItem item, ItemTemplate? meta)
    {
        var emblems = new List<FameStone>(5);
        if (item.Avatar is {} a)
            foreach (var socket in new[]{a.Socket0,a.Socket1,a.Socket2,a.Socket3,a.Socket4})
                if (socket.Type != 0 && socket.EmblemId > 0) emblems.Add(Emblem(socket.EmblemId));
        return new(item.Core.ItemId,slot,meta?.Rarity ?? 0,meta?.Grade ?? 0,
            meta is { Grade:3, Rarity:2 },emblems);
    }

    FameMedal Medal(ItemCore core, ItemTemplate? meta)
    {
        var gems = new List<FameStone>(InventoryGuardianGemService.SocketCount);
        for (int i = 0; i < InventoryGuardianGemService.SocketCount; i++)
        {
            int id = InventoryGuardianGemService.ItemId(core.GuardianGemKeys,i);
            if (id <= InventoryGuardianGemService.BaseItemId) continue;
            var gem = Template(id);
            gems.Add(new(id,Math.Max(gem?.Rarity ?? 1,gem?.Grade ?? 0)));
        }
        return new(core.ItemId,meta?.Rarity ?? 2,core.Upgrade,gems);
    }

    IReadOnlyList<IReadOnlyList<FameStone>> Collect(CollectBoxState state, long now)
    {
        var active = new List<IReadOnlyList<FameStone>>();
        foreach (var group in state.Items.GroupBy(i => i.Box))
        {
            if (!boxes.TryGet(group.Key,out var box) ||
                box.ResolveExpiration(state.Expiration(group.Key)) is long end && end <= now) continue;
            var beads = new List<FameStone>();
            foreach (var row in group.OrderBy(i => i.PhysicalSlot))
                if (box.TrySlot(row.ItemId,out var defined) && defined.PhysicalSlot == row.PhysicalSlot)
                    beads.Add(new(row.ItemId,Template(row.ItemId)?.Rarity ?? 2));
            active.Add(beads);
        }
        return active;
    }

    public FameSnapshot Calculate(Character character, DateTimeOffset now)
    {
        long second = now.ToUnixTimeSeconds();
        var gear = new List<FameEquipment>();
        var avatars = new List<FameAvatar>();
        var artifacts = new List<FameArtifact>(3);
        FamePet? pet = null;
        FameMedal? medal = null;
        foreach (var item in character.Inventory.Items)
        {
            var core = item.Core;
            if (item.Position.List != InventoryListType.Equipment || core.ItemId <= 0 || item.IsExpired(second)) continue;
            int slot = item.Position.Index;
            switch (core.Kind)
            {
                case ItemKind.Equipment when slot is (>= 12 and <= 23) or 25:
                    gear.Add(Gear(slot,core,Template(core.ItemId)));
                    break;
                case ItemKind.Avatar when slot is >= 0 and <= 10:
                    avatars.Add(Avatar(slot,item,Template(core.ItemId)));
                    break;
                case ItemKind.Creature when slot == 26:
                    pet = new(core.ItemId,Template(core.ItemId)?.Rarity ?? 3,item.Creature?.Level ?? 0,Enchant(core),artifacts);
                    break;
                case ItemKind.CreatureEquipment when slot is >= 27 and <= 29:
                    string color = slot switch { 27 => "red", 28 => "blue", _ => "green" };
                    artifacts.Add(new(core.ItemId,color,Template(core.ItemId)?.Rarity ?? 3));
                    break;
                case ItemKind.GuildMedal when slot == ItemSlotBoundService.GuildMedalEquipmentSlot:
                    medal = Medal(core,Template(core.ItemId));
                    break;
            }
        }
        return FameCalculator.Calculate(new() { Equipment=gear, Avatars=avatars, Pet=pet, Medal=medal,
            Boxes=Collect(character.CollectBox,second) },rules);
    }
}
