using System.Text.Json.Serialization;

namespace DfoServer.Game.Fame;

internal sealed record FameRankRow([property: JsonIgnore] ushort Id, string Name, int Job, string Profession, int Level,
    int Total, int Core, int Other, int RankIndex, string RankName, ushort[] Categories, long UpdatedAt)
{
    public int Rank { get; init; }
    public string CharacterId => Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class FameLeaderboard(Func<CancellationToken, FameRankRow[]> readRoster,
    Func<ushort, CancellationToken, FameRankRow?> readCharacter, string[] names, int[] thresholds)
{
    readonly object gate = new();
    readonly object scanGate = new();
    Dictionary<ushort,FameRankRow> rows = [];
    Dictionary<ushort,FameRankRow>? duringScan;
    DateTimeOffset synced = DateTimeOffset.MinValue;

    internal void Upsert(FameRankRow row)
    {
        lock (gate)
        {
            rows[row.Id] = row;
            if (duringScan != null) duringScan[row.Id] = row;
        }
    }

    internal object Query(ushort? selfId, string search, string profession, int tier, int page, int size,
        bool force, DateTimeOffset now, CancellationToken stop)
    {
        // 一次读完后才发布，取消的请求保留原榜。
        FameRankRow[] snapshot;
        long updated;
        lock (scanGate)
        {
            stop.ThrowIfCancellationRequested();
            if (now - synced >= TimeSpan.FromSeconds(force ? 5 : 30))
            {
                lock (gate) duringScan = [];
                try
                {
                    var next = readRoster(stop).ToDictionary(x => x.Id);
                    stop.ThrowIfCancellationRequested();
                    lock (gate)
                    {
                        foreach (var (key,row) in duringScan) next[key] = row;
                        rows = next;
                        synced = now;
                    }
                }
                finally { lock (gate) duringScan = null; }
            }
            if (selfId is ushort id)
            {
                FameRankRow? before;
                lock (gate) before = rows.GetValueOrDefault(id);
                var current = readCharacter(id, stop);
                lock (gate)
                {
                    if (ReferenceEquals(before, rows.GetValueOrDefault(id)))
                    {
                        if (current == null) rows.Remove(id);
                        else rows[id] = current;
                    }
                }
            }
            lock (gate) snapshot = rows.Values.ToArray();
            updated = synced.ToUnixTimeSeconds();
        }
        var ranked = snapshot.OrderByDescending(x => x.Total).ThenByDescending(x => x.Core)
            .ThenByDescending(x => x.Level).ThenBy(x => x.Id).Select((x, i) => x with { Rank = i+1 }).ToArray();
        int[] counts = new int[7];
        foreach (var row in ranked) counts[row.RankIndex]++;
        string q = search.Trim(), prof = profession.Trim();
        var filtered = ranked.Where(row => (tier is < 0 or > 6 || row.RankIndex == tier)
            && (prof.Length == 0 || string.Equals(row.Profession, prof, StringComparison.OrdinalIgnoreCase))
            && (q.Length == 0 || row.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row.Profession.Contains(q, StringComparison.OrdinalIgnoreCase) || row.RankName.Contains(q, StringComparison.OrdinalIgnoreCase))).ToArray();
        size = size <= 0 ? 10 : Math.Min(size, 50);
        int pages = Math.Max(1, (filtered.Length+size-1)/size);
        page = Math.Clamp(page, 1, pages);
        return new { totalPlayers = ranked.Length, filteredPlayers = filtered.Length, page, pageSize = size,
            totalPages = pages, updatedAt = updated, tierCounts = counts, rankNames = names, rankThresholds = thresholds,
            professions = ranked.Select(x => x.Profession).Where(x => x.Length != 0).Distinct().Order(StringComparer.Ordinal).ToArray(),
            self = ranked.FirstOrDefault(x => x.Id == selfId), items = filtered.Skip((page-1)*size).Take(size).ToArray() };
    }
}
