using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.GameWorld.Items;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing;

internal static class OpenShopDeadlineTests
{
    public static Task RunAsync(ServerOptions options, string root, TcpTestResources resources)
    {
        var r = resources.ItemResources;
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var initial = new Character(1, 0, "DateShop", 0, resources.Towns.Room, resources.Towns.InitialReturn) { Level = 95 };
        initial = initial with { Inventory = initial.Inventory with { Gold = 10_000_000 } };
        // 旧版和新版资源共享测试。只在独立目录填充历史模板，避免污染其他用例。
        var local = new ItemCatalog(resources.Archive, new Dictionary<int, string>(), new Dictionary<int, string>(), 0);
        var service = new InventoryShopService(local, r.Shops, r.GoldLimits, r.EpicPieces);
        int[] strongway = [490013014, 490013015, 490013018, 490013019, 490013020, 490013021, 490013022,
            490013024, 490013027, 490013029, 490013067, 490013315, 490013316, 490013317];
        (int Shop, long Deadline, int[] Items)[] cases =
        [
            (400000084, 1574892000, strongway), (400000086, 1574892000, strongway),
            (400000099, 1582149600, [490013820, 490014155, 490014156, 490014157]),
            (276, 1582149600, [490014158]),
            (400000102, 1584568800, [490014135, 490014136]),
            (400000097, 1584568800, [490705286]),
            (400000097, 1586383200, [490013680, 490013951, 490013952, 490013954, 490013955, 490013957,
                490013967, 490013968, 490013972, 490013976, 490705421, 490705422, 490705424, 490705437]),
            (400000072, 1593554400, [490013496, 490013502, 490013503, 490013504, 490013505, 490013506,
                490013507, 490013508, 490013510, 490013519, 490013522, 490013523, 490013524, 490013525,
                490013526, 490013527, 490013600, 490013601])
        ];
        That(cases.SelectMany(row => row.Items).Distinct().Count() == 54, "七个商店的54种商品");
        int purchases = 0;
        foreach (var (sid, deadline, ids) in cases)
        foreach (int id in ids)
        {
            var exp = new ItemExpiration(deadline);
            var template = new ItemTemplate(id, ItemKind.Consumable, 0, 1, 0, 1, 0, 0, 0, "", 0, 0, "test") { Expiration = exp };
            That(InventoryShopService.RestoreShopDeadline(sid, template) &&
                !InventoryShopService.RestoreShopDeadline(-1, template), $"核对商店和原日期 {sid}/{id}");
            foreach (var alternative in Alternatives(exp))
                That(!InventoryShopService.RestoreShopDeadline(sid, template with { Expiration = alternative }),
                    $"保留变更后的期限 {sid}/{id}");
            // 不要求新版资源仍然出售所有旧商品。存在的商品按资源中的真实价格和材料走购买流程。
            if (!r.Shops.Shops.TryGetValue(sid, out var shop) || !shop.Items.Contains(id) ||
                !r.Items.TryGet(id, out var original)) continue;
            int npc = shop.Raid ? 460 : shop.NpcId;
            var price = r.Shops.PurchasePrice(npc, sid, id, original.ShopPrice)!;
            var stock = original with { Expiration = exp };
            var fixtures = new Dictionary<int, ItemTemplate> { [id] = stock };
            foreach (var cost in price.Materials)
                fixtures[cost.ItemId] = r.Items.Get(cost.ItemId) with { Expiration = new() };
            local.PrefillTemplates(fixtures);
            var paid = InventoryRewardGrantService.TryGrantBatch(initial,
                price.Materials.Select(m => new InventoryReward(m.ItemId, m.Count)).ToArray(), local, r.GoldLimits, r.EpicPieces, now);
            That(paid.Accepted, $"准备兑换材料 {sid}/{id}");
            var role = initial with { Inventory = paid.Plan!.After };
            InventoryEventPrecondition? gate = sid switch
            {
                400000084 or 400000086 => new(new(312, OverrideActive: true), TimeProvider.System),
                400000099 => new(new(2522, OverrideActive: true), TimeProvider.System),
                _ => null
            };
            var request = new BuyItemRequest(id, 1, sid, npc);
            if (gate is not null)
                That(!service.Buy(role, request, out _, now).Accepted, $"缺少活动资格 {sid}/{id}");
            if (!price.Materials.IsEmpty)
                That(!service.Buy(initial, request, out _, now, gate).Accepted, $"缺少材料 {sid}/{id}");
            var result = service.Buy(role, request, out var receipt, now, gate);
            That(result.Accepted && receipt?.Core is { ExpireTime: ItemExpiration.MaximumUnixTime } core &&
                core.ItemId == id, $"实际购买和回执 {sid}/{id}");
            if (stock.AccountMaterial is null)
                That(result.Plan!.After.Items.Any(i => i.Core == receipt!.Core), $"库存与回执一致 {sid}/{id}");
            if (id == 490013316)
                That(receipt!.Core!.Strongway2019FrameOrigin is { Version: 1 }, "保留边框来源");
            That(ReferenceEquals(r.Items.Get(id), original) &&
                InventoryRewardGrantService.Create(stock, 1, now).IsExpired(now.ToUnixTimeSeconds()), "共享目录和其他发放渠道不变");
            purchases++;
        }
        That(purchases > 0, "至少验证一个实际购买流程");
        var old = new ItemExpiration(1574892000);
        var box = r.Items.Get(490012737) with { Expiration = ItemCatalog.RestoreMatchingBoxDeadline(490012737, old) };
        var created = InventoryRewardGrantService.Create(box, 1, now);
        That(created.ExpireTime == ItemExpiration.MaximumUnixTime &&
            (created with { ExpireTime = (int)old.AbsoluteTime }).IsExpired(now.ToUnixTimeSeconds()), "匹配礼盒只兼容新建实例");
        foreach (var other in Alternatives(old))
            That(ItemCatalog.RestoreMatchingBoxDeadline(490012737, other) == other, "匹配礼盒保留其他期限");
        foreach (int id in new[] { 490012735, 490012736, 490012698, 490012699 })
            That(ItemCatalog.RestoreMatchingBoxDeadline(id, old) == old, "同日简单、英雄礼盒及材料不套用匹配礼盒规则");
        return Task.CompletedTask;
    }

    static ItemExpiration[] Alternatives(ItemExpiration original) =>
    [
        original with { AbsoluteTime = 0 }, original with { AbsoluteTime = original.AbsoluteTime + 1 },
        original with { AbsoluteTime = 1_861_826_400 }, original with { Days = 1 },
        original with { DailyDelete = 1 }, original with { WeeklyDeleteDay = 4 }
    ];
}
