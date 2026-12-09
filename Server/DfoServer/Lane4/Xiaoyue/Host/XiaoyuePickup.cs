using DfoServer.Game.Dungeons;
using DfoServer.GameWorld.Items;

namespace DfoServer.Xiaoyue;

internal static class XiaoyuePickup
{
    internal static void Classify(DungeonGroundPickupPreparation prepared,ItemCatalog items,uint dungeonId)
    {
        var ground=prepared.Ground;
        if(ground.InventoryOrigin is not null || ground.IsGold || ground.Core.Kind!=ItemKind.Equipment) return;
        prepared.StatsDungeonId=dungeonId;
        prepared.StatsPickupMetric=items.Get(ground.Core.ItemId).Rarity switch
        {
            3=>"unique_pickup",4=>"epic_pickup",5=>"legendary_pickup",_=>null
        };
    }
}
