using DfoServer.GameWorld.Dungeons;
using DfoServer.GameWorld.Towns;

namespace DfoServer.Game.Dungeons;

// NOTI5 的 state 为当前最高可选档。正式通关成绩表每角色、地下城、难度一行，
// 同一档的耗时刷新、反复通关都不能让角色跳到更高档。
internal static class OrdinaryDifficulty
{
    internal static byte Next(TownCatalog towns, DungeonCatalog catalog, int id, byte cleared)
    {
        if (id <= 0 || cleared > 4 || !catalog.ContainsDungeon(id)) return 0;
        // 保留主线完成后才出现的普通入口，排除只有任务进行中才可见的地图。
        if (!towns.DungeonMaps.Values.Any(map => map.Error is null &&
            map.Options.Any(option => option.DungeonId == id && !option.InProgress))) return 0;
        DungeonDefinition def;
        try { def = catalog.Get(id); }
        catch (InvalidDataException) { return 0; } // 旧版本的地图可能已移除或变更。
        if (def.DungeonType is not null || def.DeclaresRequiredItem ||
            def.HasDesignatedDifficultyConstraint || def.IsRaid || def.IsTutorial ||
            !def.AllowsDifficulty(0, false) || !def.AllowsDifficulty(1, false) ||
            !def.AllowsDifficulty(cleared, false)) return 0;
        for (byte next = (byte)(cleared + 1); next <= 4; next++)
            if (def.AllowsDifficulty(next, false)) return next;
        return cleared;
    }

    internal static SortedDictionary<int, byte> Permissions(TownCatalog towns, DungeonCatalog? dungeons, IReadOnlyList<int> hoverIds,
        IReadOnlyList<(int DungeonId, byte Difficulty)> clears)
    {
        var states = new SortedDictionary<int, byte>();
        foreach (var id in hoverIds) states[id] = 1;
        if (dungeons is null) return states;
        foreach (var (id, difficulty) in clears)
        {
            var state = Next(towns, dungeons, id, difficulty);
            if (state > states.GetValueOrDefault(id)) states[id] = state;
        }
        return states;
    }
}
