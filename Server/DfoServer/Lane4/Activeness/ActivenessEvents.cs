using System.Collections.Concurrent;
using PvfLib;

namespace DfoServer.GameWorld.Activeness;

internal sealed class ActivityDungeons
{
    readonly PvfArchive pvf;
    readonly IReadOnlyDictionary<int, string> paths;
    readonly HashSet<int> cycle;
    readonly ConcurrentDictionary<int, ushort> tasks = new();

    public ActivityDungeons(PvfArchive pvf)
    {
        this.pvf = pvf;
        paths = PvfScript.List(pvf.ReadText("dungeon/dungeon.lst"));
        int[] rows = ActivityCatalog.Section(pvf, "etc/dungeoncyclesystem.etc", "dungeon cycle") ?? [];
        cycle = ReadCycle(rows, paths);
    }

    internal static HashSet<int> ReadCycle(int[] rows, IReadOnlyDictionary<int, string> paths)
    {
        if (rows.Length == 0) return [];
        // S5A9 has world/group/dungeon/count. The 90 release appends order.
        // Check each candidate against the actual dungeon index before accepting the layout.
        HashSet<int>? match = null;
        foreach (int width in new[] { 4, 5 })
        {
            if (rows.Length % width != 0) continue;
            var ids = new HashSet<int>();
            bool valid = true;
            for (int start = 0; start < rows.Length; start += width)
            {
                int id = rows[start + 2];
                if (!paths.ContainsKey(id) || rows[start + 3] <= 0 || !ids.Add(id))
                {
                    valid = false;
                    break;
                }
            }
            if (!valid) continue;
            if (match != null && !match.SetEquals(ids)) throw new InvalidDataException("Ambiguous activity dungeon cycle");
            match = ids;
        }
        return match ?? throw new InvalidDataException("Invalid activity dungeon cycle");
    }

    public ushort TaskForClear(int id) => tasks.GetOrAdd(id, Lookup);
    ushort Lookup(int id)
    {
        if (!paths.TryGetValue(id, out var path)) return 0;
        // Match the resource identity as well as the ID before accepting fixed 90 maps.
        if ((id, path) == (316, "metrocenter/hell/hell.dgn")) return 2;
        if ((id, path) is (3570, "legend/ekern/warriors/cdnf_party_warriors.dgn") or
            (3571, "legend/ekern/duel/cdnf_party_ekern2nd.dgn")) return 5;
        if (cycle.Contains(id)) return 3;
        if (pvf.ReadTokens("dungeon/" + path).Any(t => t.Type == 3 && pvf.ResolveString(t.Value) == "[dimension dungeon]")) return 7;
        return (id, path) switch
        {
            (6004, "event/2016_epciroad/epicroad_01.dgn") or (6013, "event/2016_epciroad/epicroad_02.dgn") or
            (6062, "event/2018_epciroad2/forestofsilent.dgn") or (6063, "event/2018_epciroad2/forestofdesire.dgn") or
            (6064, "event/2018_epciroad2/forestofcorruption.dgn") or (6065, "event/2018_epciroad2/forestofunrevert.dgn") => 8,
            _ => 0
        };
    }

    public static bool FinalRaid(bool single, int retries, int mode, int phase, int clears, int minimum)
        => !single && retries == 0 && clears >= minimum && minimum >= 0 &&
           ((mode is 1 or 2 && phase == 1) || (mode == 3 && phase == 0));
}
