using System.Buffers.Binary;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.Game.Dungeons;
using DfoServer.GameWorld.Towns;
using DfoServer.Network.Builders;
using DfoServer.Persistence;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing;

internal static class OrdinaryDifficultyTests
{
    public static Task RunAsync(ServerOptions options, string root, TcpTestResources resources)
    {
        const int city = 291100308, other = 291100268;
        var dungeons = SelfTestCatalogs.Dungeons(resources.Archive);
        var hover = WorldMapHoverDungeons.DungeonIds(resources.Towns);
        That(Enumerable.Range(0, 5).All(i => dungeons.Get(city).AllowsDifficulty((byte)i, false)) &&
            !hover.Contains(city) && !hover.Contains(other) && hover.Contains(8523),
            "黑暗都市有五档，哈林普通图不在原世界地图悬浮表内");

        // 2、3、4、5 档地图分别封顶，剧情专用、材料入口、灾难和无效记录均不能跨档。
        byte Next(int id, byte current) => OrdinaryDifficulty.Next(resources.Towns, dungeons, id, current);
        foreach (var (map, cap) in new (int Map, byte Cap)[] { (10, 1), (31, 2), (144, 3), (104, 4) })
        {
            for (byte cleared = 0; cleared <= cap; cleared++)
                That(Next(map, cleared) == Math.Min(cleared + 1, cap), $"地图{map}的第{cleared}档只开放下一档并按资源封顶");
            That(Next(map, (byte)(cap + 1)) == 0, $"地图{map}忽略不存在的成绩");
        }
        foreach (int id in new[] { 0, 11, 530, 7100, 7165, 7191, 8523, 9611, 291100320, int.MaxValue })
            That(Next(id, 0) == 0, $"排除特殊地图或不存在的编号{id}");
        foreach (int id in new[] { 291100268, 291100293, 291100308, 291100309, 291100317, 291100319 })
            That(Next(id, 0) == 1 && Next(id, 3) == 4 && Next(id, 4) == 4, $"哈林地图{id}普通至最高档");

        Directory.CreateDirectory(root);
        string path = Path.Combine(root, $"difficulty_test-{Guid.NewGuid():N}.db");
        CharacterRepository Open() => new(path, resources.Quests);
        var repo = Open();
        using var owner = new AccountOwners().Acquire("difficulty_test", static () => { });
        ushort Create(string name) => repo.Create(owner, CharacterCreation.Prepare(name, resources.Characters.Get(0),
            resources.Towns.Room, resources.Towns.InitialReturn, resources.Learning.Get)).Id;
        ushort first = Create("DiffOld"), second = Create("DiffAlt");

        // 模拟上线前已经提交的正式通关记录。每个难度有独立的最佳时间和实例标识。
        void Record(ushort role, int dungeon, byte difficulty, int ms, bool rollback = false)
        {
            using var db = repo.OpenXiaoyueConnection();
            using var tx = db.BeginTransaction();
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO character_dungeon_best_clear_times(
                    character_id,account,dungeon_id,difficulty,best_clear_time_ms,updated_instance_id,updated_is_new_record)
                VALUES($id,$account,$dungeon,$difficulty,$ms,$instance,0)
                """;
            cmd.Parameters.AddWithValue("$id", role);
            cmd.Parameters.AddWithValue("$account", owner.Account);
            cmd.Parameters.AddWithValue("$dungeon", dungeon);
            cmd.Parameters.AddWithValue("$difficulty", difficulty);
            cmd.Parameters.AddWithValue("$ms", ms);
            cmd.Parameters.AddWithValue("$instance", Guid.NewGuid().ToString("N"));
            That(cmd.ExecuteNonQuery() == 1, "写入一条独立的历史难度成绩");
            if (rollback) tx.Rollback();
            else tx.Commit();
        }

        IReadOnlyDictionary<int, byte> Snapshot(ushort role) =>
            OrdinaryDifficulty.Permissions(resources.Towns, dungeons, hover, repo.ReadOrdinaryDifficultyClears(owner, role));

        var initial = DungeonPackets.Permission(hover.ToDictionary(id => id, _ => (byte)1));
        That(DungeonPackets.Permission(Snapshot(first)).SequenceEqual(initial),
            "新角色保留原有悬浮快照，无历史成绩不提高难度");
        Record(first, city, 3, 23456, rollback: true);
        Record(first, 530, 3, 17345);
        Record(first, 7191, 4, 16789);
        That(DungeonPackets.Permission(Snapshot(first)).SequenceEqual(initial),
            "回滚、黎明裂缝和超星空固定副本不解锁普通图难度");

        for (byte level = 0; level <= 4; level++)
        {
            Record(first, city, level, 12000 + level * 5000);
            repo = Open();
            var states = Snapshot(first);
            That(states.Count == hover.Length + 1 && states[city] == Math.Min(level + 1, 4) &&
                !states.ContainsKey(other) && hover.All(id => states[id] == 1),
                $"重读黑暗都市第 {level} 档正式通关只开放下一档，最高档封顶，其他图不变");
        }
        That(DungeonPackets.Permission(Snapshot(second)).SequenceEqual(initial),
            "同账号新角色不继承第一角色的历史难度");
        Record(second, city, 2, 42000);
        Record(second, city, 0, 9000);
        Record(second, other, 0, 8000);
        repo = Open();
        var restored = Snapshot(second);
        That(restored[city] == 3 && restored[other] == 1 && Snapshot(first)[city] == 4 &&
            !Snapshot(first).ContainsKey(other), "后写入的低难度更快也不降档，两名角色按图独立恢复");

        // 即使以后同一张图也需要世界地图悬浮标记，固定状态 1 也不能覆盖通关权限。
        var merged = OrdinaryDifficulty.Permissions(resources.Towns, dungeons, [city, .. hover.Reverse()],
            repo.ReadOrdinaryDifficultyClears(owner, second));
        int[] expected = hover.Append(city).Append(other).Order().ToArray();
        byte[] wire = DungeonPackets.Permission(merged);
        That(BinaryPrimitives.ReadUInt16LittleEndian(wire) == expected.Length && wire.Length == 2 + expected.Length * 5 &&
            wire.SequenceEqual(DungeonPackets.Permission(restored)), "NOTI5 合并后无重复编号，排序与输入顺序无关");
        for (int i = 0; i < expected.Length; i++)
        {
            int offset = 2 + i * 5;
            That(BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(offset)) == expected[i] &&
                wire[offset + 4] == (expected[i] == city ? 3 : 1), "NOTI5 按编号升序编码悬浮状态和各图难度");
        }
        return Task.CompletedTask;
    }
}
