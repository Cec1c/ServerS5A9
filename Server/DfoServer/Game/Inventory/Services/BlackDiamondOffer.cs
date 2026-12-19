using DfoServer.Game.Dungeons;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Inventory.Services;

internal static class BlackDiamondOffer
{
    public const int Commodity = 106954, Title = 26154, Price = 2000, Days = 30;
    public const int Contract = CardMembership.BlackDiamondType;
    public const long Seconds = Days * 86400L;

    // 商品由资源目录声明。仅购买专用称号商品时开通会员，其他途径获得或穿戴称号不触发。
    public static bool IsOffer(CashShopProduct? row) =>
        row is { CommodityId: Commodity, ItemId: Title, Section: "premium" };

    public static bool Matches(CashShopProduct row) => row is
        { CommodityId: Commodity, ItemId: Title, Count: 1, CeraPrice: Price, Section: "premium",
          GoldPrice: 0, OtherPrice: 0, IsMileage: false, MileagePrice: 0 };

    public static bool IsTitle(ItemTemplate item) => item is
        { Id: Title, Kind: ItemKind.Equipment, EquipmentSlot: 13,
          Expiration: { Days: Days, AbsoluteTime: 0, DailyDelete: 0, WeeklyDeleteDay: null } };

    public static bool GrantedTitle(InventorySnapshot before, InventorySnapshot after, long at) =>
        after.Items.Count(i => i.Core.ItemId == Title) == before.Items.Count(i => i.Core.ItemId == Title) + 1 &&
        after.Items.Count(i => i is { Uid: 0, Position.List: InventoryListType.Main,
            Core: { ItemId: Title, Kind: ItemKind.Equipment } } && i.ExpireTime == at + Seconds) == 1;
}
