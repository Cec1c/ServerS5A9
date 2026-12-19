using System.Buffers.Binary;
using DfoServer.Development.Dungeons;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Skills;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Towns;
using DfoServer.Persistence;
using static DfoServer.Testing.TestCheck;
using static DfoServer.Testing.TcpPeer;

namespace DfoServer.Testing;

internal static class OrdinaryDifficultySocketTests
{
    public static async Task RunAsync(ServerOptions source, string root, TcpTestResources resources)
    {
        await FormalDungeonTcpTests.VerifyFightClubHellDifficultyAsync(source, root, resources);
        await using var fixture = new TcpTestFixture(source with { DevelopmentDungeonEntryProbe = DungeonEntryProbeMode.Disabled },
            Path.Combine(root, "difficulty-socket"), resources: resources);
        await fixture.StartAsync();
        var area = resources.Towns.Areas.Values.First(row => row.DungeonWorldMap is { } world &&
            resources.Towns.DungeonMaps[world].Options.Any(option => option.DungeonId == 104 && option.QuestId == -1));
        var done = area.Quests.Concat(area.AnyQuests.Take(1)).ToHashSet();
        done.UnionWith(area.Map(done).DungeonGates.Where(gate => gate.Conditions.Length == 0).SelectMany(gate => gate.Quests));
        var bounds = area.Map(done).Bounds.First(row => row.Conditions.Length == 0 && row.Quests.All(done.Contains)).Bounds;
        var position = new Location(area.Town, area.Area, checked((ushort)(bounds.X + bounds.Width / 2)),
            checked((ushort)(bounds.Y + bounds.Height / 2)));
        string account = fixture.Options.DevelopmentAccount;
        Character Make(string name)
        {
            using var owner = new AccountOwners().Acquire(account, () => { });
            var seed = CharacterCreation.Prepare(name, resources.Characters.Get(0), position, position, resources.Learning.Get);
            return new CharacterRepository(fixture.Database).Create(owner, seed with
            {
                Level = 85, AcceptedStoryLevel = 85, CompletedQuests = done.ToArray(),
                InitialLearning = SkillPointLedger.Synchronize(0, 0, 85, seed.InitialLearning with
                    { Experience = resources.Growth.GetLevelStartExperience(85) }, resources.Learning)
            });
        }
        var prior = Make("DiffPast");
        var fresh = Make("DiffNew");
        void Seed(int id, int difficulty, int ms) => fixture.Sql("""
            INSERT INTO character_dungeon_best_clear_times
            (character_id,account,dungeon_id,difficulty,best_clear_time_ms,updated_instance_id,updated_is_new_record)
            VALUES ($p0,$p1,$p2,$p3,$p4,$p5,1)
            """, prior.Id, account, id, difficulty, ms, Guid.NewGuid().ToString("N"));
        Seed(104, 0, 71000);
        Seed(291100319, 0, 35000);
        Seed(291100319, 2, 72000);
        Seed(530, 3, 48731);
        void Check(byte[] data, bool history, byte expectedLevel = 1)
        {
            var expected = WorldMapHoverDungeons.DungeonIds(resources.Towns).ToDictionary(id => (uint)id, _ => (byte)1);
            expected[104] = expectedLevel;
            if (history) expected[291100319] = 3;
            That(data.Length == 2 + 5 * expected.Count && U16(data) == expected.Count, "难度与世界地图悬浮合并为单份完整快照");
            for (int at = 2; at < data.Length; at += 5)
                That(expected.Remove(U32(data, at), out byte state) && data[at + 4] == state,
                    "按地图最高已通关难度开放下一档，固定难度不扩档，其他角色无串档");
            That(expected.Count == 0, "难度快照完整且各项唯一");
        }
        for (int login = 0; login < 2; login++)
        {
            using var priorPeer = Open(fixture);
            priorPeer.Select(prior.Slot, prepared: true, resumeTown: true, room: false);
            Check(priorPeer.DungeonPermission, true);
        }
        byte available = 0, highest = 0;
        foreach (byte manual in new byte[] { 0, 0, 1, 2, 3, 4, 0 })
        {
            using var peer = Open(fixture);
            peer.Select(fresh.Slot, prepared: true, resumeTown: true, room: false);
            if (available == 0) WorldMapHoverTests.AssertPermissionBody(peer.DungeonPermission, resources.Towns);
            else Check(peer.DungeonPermission, false, available);
            var notice = FormalDungeonTcpTests.ClearGrandineDifficulty(peer, resources, fresh, manual);
            highest = Math.Max(highest, manual);
            if (manual == available && available < 4)
            {
                available++;
                Check(notice, false, available);
            }
            else That(notice.Length == 0, "重复、降档或最高档通关不重复解锁");
            That(fixture.Query("SELECT max(difficulty) FROM character_dungeon_best_clear_times WHERE character_id=$p0 AND dungeon_id=104",
                fresh.Id) is [[long best]] && best == highest,
                "只存本次实际成绩，下一档由玩家手选");
        }
    }
}

internal static partial class FormalDungeonTcpTests
{
    internal static async Task VerifyFightClubHellDifficultyAsync(ServerOptions source, string root, TcpTestResources resources)
    {
        const int club = 291100319;
        await using var fixture = new TcpTestFixture(source with { DevelopmentDungeonEntryProbe = DungeonEntryProbeMode.Disabled },
            Path.Combine(root, "difficulty-club-hell"), resources: resources);
        var area = resources.Towns.Areas.Values.First(row => row.Level <= 95 && row.DungeonWorldMap is { } world &&
            resources.Towns.DungeonMaps[world].Options.Any(option => option.DungeonId == club));
        var done = new HashSet<int>(area.Quests) { 6080 };
        done.UnionWith(area.AnyQuests.Take(1));
        done.UnionWith(area.Map(done).DungeonGates.Where(gate => gate.Conditions.Length == 0).SelectMany(gate => gate.Quests));
        var bounds = area.Map(done).Bounds.First(row => row.Conditions.Length == 0 && row.Quests.All(done.Contains)).Bounds;
        var position = new Location(area.Town, area.Area, checked((ushort)(bounds.X + bounds.Width / 2)),
            checked((ushort)(bounds.Y + bounds.Height / 2)));
        string account = fixture.Options.DevelopmentAccount;
        Character role;
        using (var owner = new AccountOwners().Acquire(account, () => { }))
        {
            var seed = CharacterCreation.Prepare("ClubHell", resources.Characters.Get(0), position, position, resources.Learning.Get);
            var repository = new CharacterRepository(fixture.Database);
            role = repository.Create(owner, seed with
            {
                Level = 95, AcceptedStoryLevel = 95, CompletedQuests = done.ToArray(),
                InitialLearning = SkillPointLedger.Synchronize(0, 0, 95, seed.InitialLearning with
                    { Experience = resources.Growth.GetLevelStartExperience(95) }, resources.Learning)
            });
            role = repository.CommitInventory(owner, role, new(role.Inventory, role.Inventory with
                { Items = role.Inventory.Items.Add(new(0, new(InventoryListType.Main, 121), new(3330, ItemKind.Material, 30))) },
                "test_club_hell_ticket"));
        }
        fixture.Sql("""
            INSERT INTO guilds(guild_id,name,address,master_character_id,public_funds,created_at_unix)
            VALUES(94,'深渊测试','club-hell',$p0,2000000,1600000000);
            INSERT INTO guild_members(guild_id,character_id,grade,joined_at_unix) VALUES(94,$p0,0,1600000000);
            INSERT INTO guild_benefits(guild_id,type,value,expires_unix) VALUES(94,3,167,0);
            INSERT INTO character_dungeon_best_clear_times
                (character_id,account,dungeon_id,difficulty,best_clear_time_ms,updated_instance_id,updated_is_new_record)
            VALUES($p0,$p1,$p2,0,35000,$p3,1)
            """, role.Id, account, club, Guid.NewGuid().ToString("N"));
        await fixture.StartAsync();
        using var peer = Open(fixture);
        peer.Select(role.Slot, prepared: true, resumeTown: true, room: false);
        peer.CheckGuildPassiveBuffs(peer.Expect(0, 487));
        static byte ClubLevel(byte[] body) => Enumerable.Range(0, U16(body))
            .Where(i => U32(body, 2 + 5 * i) == club).Select(i => body[6 + 5 * i]).Single();
        That(ClubLevel(peer.DungeonPermission) == 1, "搏击俱乐部历史普通成绩开放困难");
        SelectMap(peer, incompleteHellQuest: false, daybreakRemaining: 2);
        var request = Selection(1);
        BinaryPrimitives.WriteUInt32LittleEndian(request, club);
        request[7] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), 0);
        peer.Send(16, request);
        var info = peer.Expect(0, 28).Body;
        var map = peer.Expect(0, 29).Body;
        That(U32(info) == club && info[4] == 1 && U16(info, 14) == 1 && map[7] == 1,
            "手动选择搏击俱乐部困难并挑战深渊派对");
        peer.Expect(0, 14);
        var maze = SelfTestCatalogs.Dungeons(resources.Archive).Get(club).Mazes.Single(row => row.SourceOrdinal == info[7]);
        var path = QuestStoryRouteTests.Path(maze.StaticTopology, new(map[0], map[1]), new(info[8], info[9]));
        bool waves = false, hellClear = false;
        int permits = 0;
        foreach (var point in path)
        {
            if (point != path[0])
            {
                var move = new byte[100];
                move[0] = (byte)point.X;
                move[1] = (byte)point.Y;
                peer.Send(45, move);
                peer.Expect(1, 45, [1]);
                map = peer.Expect(0, 29).Body;
                var notices = PartyDungeonTcpTests.Drain(peer);
                if (point.X == info[10] && point.Y == info[11])
                    waves = notices.Any(p => p is { Kind: 0, Opcode: 679 } && U32(p.Body) > 0);
            }
            Load(peer, fatigue: false);
            PartyDungeonTcpTests.Drain(peer);
            foreach (int at in Enumerable.Range(0, map[18]).Select(i => 19 + 22 * i)
                .Where(i => map[i + 21] == 0 && map[i + 13] != 9).OrderBy(i => map[i + 13] == 3))
            {
                peer.Send(39, Death(U16(map, at + 6), peer.Id, map[at + 12]));
                var deaths = PartyDungeonTcpTests.Drain(peer);
                hellClear |= deaths.Any(p => p is { Kind: 0, Opcode: 789 });
                permits += deaths.Count(p => p is { Kind: 0, Opcode: 31 });
            }
        }
        That(waves && hellClear && permits == 1, "真实清完搏击俱乐部深渊波次及终点Boss，仅获一次结算许可");
        // 公会贡献刷新还会投递成员列表应答，普通组队用例的收包范围不含该应答。
        WirePacket[] ReadGuildResult()
        {
            peer.SendBarrier();
            var rows = new List<WirePacket>();
            while (rows.Count < 200)
            {
                var packet = peer.Read();
                if (packet is { Kind: 1, Opcode: 1347 })
                {
                    Bytes(packet.Body, [1], "公会深渊结算后同一连接仍可应答");
                    return rows.ToArray();
                }
                rows.Add(packet);
            }
            throw new InvalidOperationException("公会深渊结算或回城通知超过上限");
        }
        peer.Send(46, DungeonSettlementProtocolTests.Report(peer.Id, 99));
        var result = ReadGuildResult();
        int clear = Array.FindIndex(result, p => p is { Kind: 0, Opcode: 35 });
        int removed = Array.FindIndex(result, clear + 1, p => p is { Kind: 0, Opcode: 488 });
        int added = Array.FindIndex(result, removed + 1, p => p is { Kind: 0, Opcode: 487 });
        var permission = result.Single(p => p is { Kind: 0, Opcode: 5 });
        That(clear >= 0 && removed > clear && added > removed && Array.IndexOf(result, permission) > added,
            "公会角色依次收到通关奖励、旧加成移除、新加成生效、难度更新");
        peer.CheckGuildPassiveBuffs(result[added]);
        That(ClubLevel(permission.Body) == 2 &&
            fixture.Query("SELECT difficulty FROM character_dungeon_best_clear_times WHERE character_id=$p0 AND dungeon_id=$p1 ORDER BY difficulty",
                role.Id, club) is [[0L], [1L]], "公会角色困难深渊结算保留成绩并在通关后解锁下一档");
        peer.Send(72, [1, 0]);
        peer.Expect(1, 72, [1, 1, 2]);
        That(ReadGuildResult().Any(p => p is { Kind: 0, Opcode: 24 }),
            "收到难度解锁后同一连接仍可再次挑战，深渊票不足正常回城");
    }

    internal static byte[] ClearGrandineDifficulty(TcpPeer peer, TcpTestResources resources, Character fresh, byte manual)
    {
        SelectMap(peer, incompleteHellQuest: HasIncompleteHellQuest(resources, fresh));
        var request = Selection(manual);
        BinaryPrimitives.WriteUInt32LittleEndian(request, 104);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), 0);
        peer.Send(16, request);
        var info = peer.Expect(0, 28).Body;
        That(U32(info) == 104 && info[4] == manual, $"手动选择格兰迪发电站第{manual}档");
        var map = peer.Expect(0, 29).Body;
        var maze = SelfTestCatalogs.Dungeons(resources.Archive).Get(104).Mazes[info[7]];
        var path = QuestStoryRouteTests.Path(maze.StaticTopology, new(map[0], map[1]), new(info[8], info[9]));
        foreach (var point in path)
        {
            if (point != path[0])
            {
                var move = new byte[100];
                move[0] = (byte)point.X;
                move[1] = (byte)point.Y;
                peer.Send(45, move);
                peer.Expect(1, 45, [1]);
                map = peer.Expect(0, 29).Body;
            }
            Load(peer, fatigue: false);
            PartyDungeonTcpTests.Drain(peer);
            foreach (int at in Enumerable.Range(0, map[18]).Select(i => 19 + 22 * i)
                .Where(i => map[i + 13] <= 3 && map[i + 21] == 0).OrderBy(i => map[i + 13] == 3))
            {
                ushort key = U16(map, at + 6);
                peer.Send(39, Death(key, peer.Id, map[at + 12]));
                var rows = PartyDungeonTcpTests.Drain(peer);
                That(rows.Any(p => p is { Kind: 0, Opcode: 38 } && U16(p.Body) == key) &&
                    !rows.Any(p => p is { Kind: 0, Opcode: 5 }), "击杀尚未结算时不提前发放难度");
            }
        }
        peer.Send(46, DungeonSettlementProtocolTests.Report(peer.Id, 99));
        var result = PartyDungeonTcpTests.Drain(peer);
        int clear = Array.FindIndex(result, p => p is { Kind: 0, Opcode: 35 });
        int permission = Array.FindIndex(result, p => p is { Kind: 0, Opcode: 5 });
        That(clear >= 0 && (permission < 0 || permission > clear), "格兰迪难度更新只能在正式结算后下发");
        return permission < 0 ? [] : result.Single(p => p is { Kind: 0, Opcode: 5 }).Body;
    }
}
