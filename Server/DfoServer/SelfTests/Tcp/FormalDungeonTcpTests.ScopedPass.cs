using System.Buffers.Binary;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.Game.Skills;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Towns;
using DfoServer.Persistence;
using static DfoServer.Testing.TestCheck;
using static DfoServer.Testing.TcpPeer;

namespace DfoServer.Testing;

internal static partial class FormalDungeonTcpTests
{
    static async Task VerifyCosmoTicketExpiryAsync(ServerOptions source, string root, TcpTestResources resources)
    {
        var cosmoArea = resources.Towns.Areas.Values.First(row => row.DungeonWorldMap is { } world &&
            resources.Towns.DungeonMaps[world].Options.Any(option => option.DungeonId == 7191));
        var completed = new HashSet<int>(cosmoArea.Quests) { 6080, 10112 };
        if (cosmoArea.AnyQuests.Length != 0) completed.Add(cosmoArea.AnyQuests[0]);
        var cosmoWalk = cosmoArea.Map(completed).Bounds.First(row => row.Conditions.Length == 0 && row.Quests.All(completed.Contains)).Bounds;
        var position = new Location(cosmoArea.Town, cosmoArea.Area, checked((ushort)(cosmoWalk.X + cosmoWalk.Width / 2)),
            checked((ushort)(cosmoWalk.Y + cosmoWalk.Height / 2)));
        const int longPass = 490014154, dailyPass = 490705058;
        await using var fixture = new TcpTestFixture(source, Path.Combine(root, "cosmo-pass-order"), resources: resources);
        await fixture.StartAsync();
        var now = fixture.UtcNow;
        int early = resources.ItemResources.Items.Get(dailyPass).Expiration.Resolve(now, stackable: true);
        int later = checked(early + 86400);
        var repository = new CharacterRepository(fixture.Database);
        Character role;
        InventorySlot first, second;
        using (var owner = new AccountOwners().Acquire(fixture.Options.DevelopmentAccount, () => { }))
        {
            var seed = CharacterCreation.Prepare("CosmoExpiry", resources.Characters.Get(0), position, position, resources.Learning.Get);
            var bag = seed.Inventory;
            InventorySlot Add(int id, int count, int? expires = null)
            {
                var template = resources.ItemResources.Items.Get(id);
                var slot = new InventorySlot(InventoryListType.Main, ItemSlotBoundService.Range(template.Kind, bag).Start);
                while (bag.Find(slot) is not null) slot = slot with { Index = checked((short)(slot.Index + 1)) };
                var core = InventoryRewardGrantService.Create(template, count, now);
                if (expires is { } deadline) core = core with { ExpireTime = deadline };
                bag = bag with { Items = bag.Items.Add(new(0, slot, core)) };
                return slot;
            }
            var reserved = Add(longPass, 1, ItemExpiration.MaximumUnixTime);
            second = Add(dailyPass, 1, later);
            first = Add(dailyPass, 1, early);
            That(early > now.ToUnixTimeSeconds() && reserved.Index < second.Index && second.Index < first.Index,
                "超星空长效票在前，两张同编号日票按到期倒序置于后方");
            Add(3330, 40);
            Add(10305821, 4);
            role = repository.Create(owner, seed with
            {
                Inventory = bag, Level = 95, AcceptedStoryLevel = 95, CompletedQuests = completed.ToArray(),
                InitialLearning = SkillPointLedger.Synchronize(0, 0, 95, seed.InitialLearning with
                    { Experience = resources.Growth.GetLevelStartExperience(95) }, resources.Learning)
            });
        }
        using var peer = Open(fixture);
        peer.Select(role.Slot, prepared: true, resumeTown: true, room: false);
        long Count(int id, int deadline = -1) => Convert.ToInt64(fixture.Query("""
            SELECT coalesce(sum(json_extract(item_core,'$.Value')),0) FROM character_inventory_items
            WHERE character_id=$p0 AND json_extract(item_core,'$.ItemId')=$p1
              AND ($p2=-1 OR json_extract(item_core,'$.ExpireTime')=$p2)
            """, peer.Id, id, deadline)[0][0]);
        byte[] request = new byte[25];
        BinaryPrimitives.WriteUInt32LittleEndian(request, 7191);
        request[4] = 4;
        request[7] = 1;
        request[9] = request[10] = byte.MaxValue;
        foreach (var expected in new[] { first, second })
        {
            SelectMap(peer, daybreakRemaining: 2);
            peer.Send(16, request);
            That(U32(peer.Expect(0, 28).Body) == 7191 && peer.Expect(0, 29).Body[7] == 1, "超星空限时票实际入场");
            var change = peer.Expect(0, 14).Body;
            That(change[0] == (byte)expected.List && U16(change, 1) == 1 && U16(change, 3) == expected.Index &&
                U32(change, 5) == uint.MaxValue, "背包更新只清空实际最早到期的超星空票格");
            peer.Barrier();
            That(Count(dailyPass, early) == 0 && Count(dailyPass, later) == (expected == first ? 1 : 0) &&
                Count(longPass) == 1 && Count(3330) == 40 && Count(10305821) == 4,
                "超星空入场和重进均按期限扣一张，不动长效票、邀请函和灵石");
            Load(peer, fatigue: false);
            peer.Expect(0, 36);
            peer.Barrier();
            peer.Send(42);
            peer.Expect(1, 42, [1]);
            peer.Expect(0, 3);
            peer.Expect(0, 24);
            RefreshedQuests(peer);
            peer.Barrier(packet => That(packet is { Kind: 0, Opcode: 1707, Body: [0, 0, 0 or 1, 0] },
                "退回城镇仅接受有效的跳跃开关通知"));
        }
    }

    public static async Task RunScopedHellPassAsync(ServerOptions source, string root, TcpTestResources resources)
    {
        await VerifyCosmoTicketExpiryAsync(source, root, resources);
        await using var fixture = new TcpTestFixture(source, Path.Combine(root, "scoped-hell-pass"), resources: resources);
        await fixture.StartAsync();
        var growth = SelfTestCatalogs.Growth(resources.Archive, resources.Learning);
        foreach (int dungeon in new[] { 190, 310, 291100308, 7539, 7191 })
        {
            bool allowed = dungeon is 190 or 310;
            var (done, position) = DungeonEntryCostTests.Selection(resources.Towns, dungeon);
            var area = resources.Towns.Areas[(position.Town, position.Area)];
            var world = resources.Towns.DungeonMaps[area.DungeonWorldMap!.Value];
            That(!done.Overlaps(world.HellLegendQuests), "普通深渊夹具不移除城镇和边界必需前置任务");
            done.UnionWith(resources.Quests.All.Select(quest => quest.Id));
            // 本组验证普通深渊抵料；沿已有普通掉落夹具策略，不完成独立星空前置。
            done.ExceptWith(world.HellLegendQuests);
            Character created;
            using (var owner = new AccountOwners().Acquire(fixture.Options.DevelopmentAccount, () => { }))
            {
                var candidate = CharacterCreation.Prepare("Scope" + dungeon % 10000, resources.Characters.Get(0), position, position, resources.Learning.Get);
                var repository = new CharacterRepository(fixture.Database, resources.Quests);
                created = repository.Create(owner, candidate with
                {
                    Level = 95, AcceptedStoryLevel = 95, CompletedQuests = [.. done],
                    InitialLearning = SkillPointLedger.Synchronize(0, 0, 95, candidate.InitialLearning with
                        { Experience = growth.GetLevelStartExperience(95) }, resources.Learning)
                });
                var items = resources.ItemResources;
                var inventory = new InventoryService(items.Items, items.GoldLimits, items.EpicPieces);
                var grant = inventory.Grant(created, [new(10161613, 2), new(3330, 60), new(10305821, 4)]);
                That(grant.Accepted, "受限券TCP夹具必须成功发放真实门票及回退材料");
                created = InventoryService.Commit(repository, owner, created, grant);
            }
            using var peer = Open(fixture);
            peer.Select(created.Slot, prepared: true, resumeTown: true, room: false);
            SelectMap(peer, incompleteHellQuest: false,
                daybreakRemaining: dungeon is 291100308 or 7191 ? (byte)2 : null);
            byte[] request = Selection(dungeon == 7539 ? (byte)2 : (byte)4);
            BinaryPrimitives.WriteUInt32LittleEndian(request, (uint)dungeon);
            BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), 0);
            request[7] = 1;
            peer.Send(16, request);
            That(U32(peer.Expect(0, 28).Body) == dungeon, "受限券测试沿真实16进入所选图");
            peer.Expect(0, 29); peer.Expect(0, 14); peer.Barrier();
            long passCount = CountItem(peer.Id, 10161613), invitations = CountItem(peer.Id, 3330);
            That(passCount == (allowed ? 1 : 2) && (allowed ? invitations == 60 : invitations < 60),
                "寂静城和地轨扣斗鬼不扣邀请函，哈林、inferno及cosmo不消费斗鬼");
            string before = fixture.Snapshot();
            peer.Send(16, request); peer.Barrier();
            That(fixture.Snapshot() == before, "加载中重复16不重扣受限券或邀请函");
            Load(peer);
        }
        long CountItem(ushort character, int item) => Convert.ToInt64(fixture.Query(
            "SELECT coalesce(sum(json_extract(item_core,'$.Value')),0) FROM character_inventory_items WHERE character_id=$p0 AND json_extract(item_core,'$.ItemId')=$p1",
            character, item).Single()[0]);
    }
}
