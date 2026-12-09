using System.Collections.Immutable;
using DfoServer.Game.Dungeons;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;
using PvfLib;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static class SkyPickupEntitlementTests
{
    public static void RunCore()
    {
        int start = Count;
        const int now = 1_800_000_000;
        var time = DateTimeOffset.FromUnixTimeSeconds(now);
        int[] ids = [401, 512, 623, 734, 845, 956, 1067, 1178];
        var templates = ids.Select((id, slot) => new ItemTemplate(id, ItemKind.Avatar, (byte)slot,
            1, 0, 1, 0, 2, 3, "", ushort.MaxValue, 0, "") { RareSkyPart = true }).ToArray();
        var catalog = new ItemCatalog(null!, new Dictionary<int, string>(), new Dictionary<int, string>(), 0);
        catalog.PrefillTemplates(templates.ToDictionary(t => t.Id));
        var worn = ids.Select((id, slot) => new InventoryItem(slot + 1, new(InventoryListType.Equipment, (short)slot),
            new(id, ItemKind.Avatar, slot + 1)) { Avatar = new() }).ToImmutableArray();
        var inventory = new InventorySnapshot(worn.Reverse().ToImmutableArray());
        var initial = SkyPickupEntitlement.Evaluate(inventory, catalog, time);
        That(initial is { ExpiresAtUnixSeconds: null } && initial.TemplateIds.SequenceEqual(ids),
            "八个合法主部位按实际穿戴槽排序，永久装扮无截止时间");

        bool Disabled(IEnumerable<InventoryItem> rows) =>
            SkyPickupEntitlement.Evaluate(new([.. rows]), catalog, time) is null;
        for (int slot = 0; slot < 8; slot++)
        {
            var piece = worn[slot];
            That(Disabled(worn.RemoveAt(slot)), "缺少主部位 " + slot);
            That(Disabled(worn.SetItem(slot, piece with { Position = new(InventoryListType.Avatar, (short)slot) })),
                "装扮背包中的同件物品不能充当穿戴 " + slot);
            That(Disabled(worn.SetItem(slot, piece with { Avatar = new() { ExpireTime = now } })),
                "实例在截止秒失效 " + slot);
        }
        foreach (short extra in new short[] { 8, 9, 10, 11, 13, 26 })
            That(Disabled(worn.SetItem(0, worn[0] with { Position = new(InventoryListType.Equipment, extra) })),
                "额外部位不能补齐缺件 " + extra);
        That(Disabled(worn.SetItem(7, worn[7] with { Core = worn[7].Core with { ItemId = ids[0] } })),
            "另一主槽的合法模板不能顶替本槽");
        That(Disabled(worn.SetItem(0, worn[0] with { Avatar = null })), "缺少穿戴详情");
        That(Disabled(worn.Add(worn[0])), "冲突穿戴格不给资格");
        That(Disabled(worn.SetItem(0, worn[0] with { Core = worn[0].Core with { ItemId = 999 },
            Avatar = new() { ClearAvatarId = ids[0] } })), "未知真身不能依靠复制外观取得资格");
        var limited = new InventorySnapshot(worn
            .SetItem(2, worn[2] with { Avatar = new() { ExpireTime = now + 7 } })
            .SetItem(5, worn[5] with { Avatar = new() { ExpireTime = now + 2 } }));
        That(SkyPickupEntitlement.Evaluate(limited, catalog, time)?.ExpiresAtUnixSeconds == now + 2,
            "快照取八件中最早的到期时间");
        That(SkyPickupEntitlement.Evaluate(limited, catalog, time.AddSeconds(2)) is null, "静止穿戴也按期失效");
        catalog.PrefillTemplates(new Dictionary<int, ItemTemplate> { [ids[2]] = templates[2] with { RareSkyPart = false } });
        That(Disabled(worn), "同名同品级但未获资源认定的装扮不计入");
        const string valid = "[grade]\n3\n[rarity]\n2\n[part set index]\n3";
        bool Eligible(string script) => ItemCatalog.ReadRareSkyPart(new PvfDocument(script));
        That(Eligible(valid), "显式品级、稀有度及套装均匹配");
        foreach (var invalid in new[] { valid.Replace("[grade]\n3", "[grade]\n2"),
            valid.Replace("[rarity]\n2", "[rarity]\n3"), valid.Replace("[part set index]\n3", ""),
            valid + "0", valid + "\n[part set index]\n3", valid + "\t4",
            valid.Replace("[part set index]\n3", "[bonus]\n[part set index]\n3\n[/bonus]") })
            That(!Eligible(invalid), "错误、缺失、重复或非单值的资源声明");
        var parent = new PvfDocument(valid);
        That(ItemCatalog.ReadRareSkyPart(new PvfDocument("[name]\n`variant`", parent)) &&
            !ItemCatalog.ReadRareSkyPart(new PvfDocument("[part set index]\n0", parent)),
            "子模板继承有效声明，显式覆盖优先");
        Console.WriteLine($"PASS {Count - start} 天空八件穿戴及资源资格断言");
    }

    public static void RunResources(ItemCatalog items, PvfArchive archive, bool? expectRestored = null)
    {
        int start = Count;
        int[] ids = [101550535, 101560695, 101570449, 101500716, 101510880, 101540633, 101520519, 101530478];
        var worn = ids.Select((id, slot) => new InventoryItem(slot + 1, new(InventoryListType.Equipment, (short)slot),
            new(id, ItemKind.Avatar, slot + 1)) { Avatar = new() }).ToImmutableArray();
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var result = SkyPickupEntitlement.Evaluate(new(worn), items, now);
        That(result is not null && result.TemplateIds.SequenceEqual(ids), "D95实际八件经生产目录确认");
        var replacement = worn[0] with { Core = worn[0].Core with { ItemId = 101550536 } };
        That(SkyPickupEntitlement.Evaluate(new(worn.SetItem(0, replacement)), items, now)?.TemplateIds[0] == 101550536,
            "同槽另一件合格模板可以混搭，投影新的真身ID");
        var paths = PvfScript.List(archive.ReadText("equipment/equipment.lst"));
        int[] gunnerIds = [104550528, 104560702, 104570470, 104500727, 104510890, 104540650, 104520517, 104530472];
        var gunner = worn.Select((item, slot) => item with { Core = item.Core with { ItemId = gunnerIds[slot] } }).ToImmutableArray();
        That(SkyPickupEntitlement.Evaluate(new(gunner), items, now)?.TemplateIds.SequenceEqual(gunnerIds) == true,
            "枪手对照组的八个部位均合格");
        var pair = gunner;
        bool bothQualify = true;
        foreach (var (slot, id) in new[] { (0, 47121), (6, 48307) })
        {
            var document = EquipmentFile.ReadScript(archive.ReadText, "equipment/" + paths[id]);
            int? setIndex = document.ReadRootInt32("part set index");
            if (expectRestored.HasValue)
                That(setIndex == (expectRestored.Value ? 3 : (int?)null),
                    $"{id} 预期套装声明 {(expectRestored.Value ? "3" : "缺省")}，实际 {setIndex?.ToString() ?? "缺省"}");
            bool qualifies = expectRestored ?? (setIndex == 3);
            bothQualify &= qualifies;
            replacement = gunner[slot] with { Core = gunner[slot].Core with { ItemId = id } };
            var expected = (int[])gunnerIds.Clone();
            expected[slot] = id;
            var single = SkyPickupEntitlement.Evaluate(new(gunner.SetItem(slot, replacement)), items, now);
            That(qualifies ? single?.TemplateIds.SequenceEqual(expected) == true : single is null,
                "旧版样本按本服资源的套装声明判定 " + id);
            pair = pair.SetItem(slot, replacement);
            Console.WriteLine($"D95 {id}: part set index 3 = {setIndex == 3}, entitled = {single is not null}");
        }
        var combined = SkyPickupEntitlement.Evaluate(new(pair), items, now);
        That(bothQualify ? combined?.TemplateIds.SequenceEqual(pair.Select(row => row.Core.ItemId)) == true : combined is null,
            "同一枪手同时穿两件旧装扮，消息按实际槽位返回八件或清除资格");
        That(SkyPickupEntitlement.Evaluate(new(pair.RemoveAt(3)), items, now) is null &&
            SkyPickupEntitlement.Evaluate(new(pair.SetItem(6, pair[6] with { Avatar = new() { ExpireTime = 1_800_000_000 } })), items, now) is null,
            "两件来源修复后仍需穿齐有效八件");
        Console.WriteLine($"PASS {Count - start} D95 真实装扮资格断言");
    }
}
