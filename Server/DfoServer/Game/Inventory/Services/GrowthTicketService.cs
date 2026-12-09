using System.Collections.Immutable;
using System.Security.Cryptography;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Inventory.Services;

internal sealed record GrowthTarget(InventoryItem Item, string Name);
internal sealed record GrowthPreview(ushort CharacterId, InventoryItem Ticket, long Until,
    ImmutableArray<byte> Nonce, ImmutableArray<GrowthTarget> Targets);

internal sealed class GrowthTicketService(Func<int, ItemTemplate> template, Func<int, EnhancementMode, bool> allows,
    Func<byte, int, ushort> baseValue)
{
    public GrowthTicketService(ItemCatalog items, EnhancementCatalog enhancements, AmplificationCatalog amps)
        : this(items.Get, enhancements.Allows, (type, rarity) => amps.Rules.BaseValue(type, rarity)) { }

    public const int Unified = GrowthTicketDefinition.Unified;
    public static bool IsTicket(int id) => GrowthTicketDefinition.Known(id);
    public static bool AccountEquipment(ItemTemplate item) => item.Kind == ItemKind.Equipment &&
        GrowthTicketDefinition.Account(item.AttachType);

    public static bool SaleAllowed(BuyItemRequest request, ItemTemplate item) =>
        request.NpcId == 2 && request.ShopId == 15 && request.ItemId == Unified && item.Id == Unified &&
        request.Count is 0 or 1 && AccountEquipment(item) && item.ShopPrice.Gold == 0 &&
        item.ShopPrice.Materials is [{ ItemId: 10158124, Count: 3 }];

    static bool ValidState(ItemCore core) => core.AmplifyType == 0 ? core.AmplifyValue == 0 :
        core.AmplifyType is >= 1 and <= 4 && core.AmplifyValue > 0;

    public static bool TrainingAllowed(InventoryItem item, ItemTemplate definition, long now) =>
        AccountEquipment(definition) && item.Core.ItemId == definition.Id && ValidState(item.Core) &&
        item.Core.Kind == ItemKind.Equipment && item.Uid > 0 && !item.Core.IsRental &&
        item.Core.EquipmentLockId == 0 && !item.IsExpired(now) && item.Core.Durability == definition.Durability;

    static bool InBag(InventorySnapshot bag, InventoryItem item) =>
        item.Position is { List: InventoryListType.Main, Index: >= 9 and <= 64 } &&
        ItemSlotBoundService.Allows(bag, item.Position, ItemKind.Equipment);

    bool TicketUsable(InventorySnapshot bag, InventoryItem ticket, long now) =>
        IsTicket(ticket.Core.ItemId) && ticket.Core.Upgrade > 0 && InBag(bag, ticket) &&
        TrainingAllowed(ticket, template(ticket.Core.ItemId), now);

    ItemTemplate? ResolveTarget(InventorySnapshot bag, InventoryItem ticket, InventoryItem target, long now, out ushort value)
    {
        value = 0;
        var core = target.Core;
        if (!InBag(bag, target) || target.Uid <= 0 || target.Uid == ticket.Uid || IsTicket(core.ItemId) ||
            core.Kind != ItemKind.Equipment || core.IsRental || core.EquipmentLockId != 0 || target.IsExpired(now) ||
            core.Upgrade >= ticket.Core.Upgrade || !ValidState(core)) return null;
        var type = ticket.Core.AmplifyType;
        if (type == 0 && core.AmplifyType != 0) return null;
        var definition = template(core.ItemId);
        if (definition.Id != core.ItemId || definition.Kind != ItemKind.Equipment ||
            definition.EquipmentSlot is not (12 or >= 14 and <= 25) || core.Durability != definition.Durability ||
            !allows(core.ItemId, type == 0 ? EnhancementMode.Reinforce : EnhancementMode.Amplify)) return null;
        if (type != 0 && (definition.MinimumLevel < 55 || definition.Rarity < 2 ||
            (value = baseValue(type, definition.Rarity)) == 0)) return null;
        return definition;
    }

    public GrowthPreview? Open(Character character, InventoryItem ticket, long now)
    {
        var bag = character.Inventory;
        if (bag.Find(ticket.Position) != ticket || !TicketUsable(bag, ticket, now)) return null;
        var targets = ImmutableArray.CreateBuilder<GrowthTarget>();
        foreach (var target in bag.Items.Where(i => InBag(bag, i)).OrderBy(i => i.Position.Index))
        {
            try
            {
                if (ResolveTarget(bag, ticket, target, now, out _) is { } definition)
                    targets.Add(new(target, definition.Name));
            }
            catch (Exception e) when (ResourceError(e)) { /* 90 的预览跳过无法解析的单个目标。 */ }
        }
        return new(character.Id, ticket, checked(now + 120), [.. RandomNumberGenerator.GetBytes(16)], targets.ToImmutable());
    }

    public static bool ResourceError(Exception e) => e is InvalidDataException or FileNotFoundException or KeyNotFoundException;

    public InventoryResult Apply(Character character, GrowthPreview preview, short slot, long now)
    {
        var bag = character.Inventory;
        if (character.Id != preview.CharacterId || now >= preview.Until ||
            bag.Find(preview.Ticket.Position) is not { } ticket || ticket != preview.Ticket ||
            preview.Targets.FirstOrDefault(row => row.Item.Position.Index == slot)?.Item is not { } frozen ||
            bag.Find(frozen.Position) is not { } target || target != frozen ||
            !TicketUsable(bag, ticket, now) || ResolveTarget(bag, ticket, target, now, out ushort value) is null)
            return InventoryResult.Reject(2);
        var core = target.Core with { Attr = (byte)((target.Core.Attr & 0xe0) | ticket.Core.Upgrade) };
        if (ticket.Core.AmplifyType != 0) core = core with { AmplifyType = ticket.Core.AmplifyType, AmplifyValue = value };
        var after = bag with { Items = bag.Items.Remove(ticket).Replace(target, target with { Core = core }) };
        after.Validate();
        long deadline = preview.Until;
        if (ticket.ExpireTime > 0) deadline = Math.Min(deadline, ticket.ExpireTime);
        if (target.ExpireTime > 0) deadline = Math.Min(deadline, target.ExpireTime);
        return new(true, 0, new(bag, after, "growth_ticket_apply", new(character, deadline)));
    }
}
