using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using PvfLib;

namespace DfoServer.GameWorld.Activeness;

internal sealed record ActivityTask(ushort ID, ushort Target, ushort Points);
internal sealed record ActivityReward(ushort ID, ushort Required, uint HappyTokens, uint PotionID,
    uint PotionCount, uint InvitationID, uint InvitationCount);

internal sealed class ActivityCatalog
{
    public const string Path = "etc/chn_actionpointsystem.etc";
    public ImmutableArray<ActivityTask> Tasks { get; }
    public ImmutableArray<ActivityReward> Rewards { get; }
    public long Fingerprint { get; }

    internal ActivityCatalog(ImmutableArray<ActivityTask> tasks, ImmutableArray<ActivityReward> rewards)
    {
        Tasks = tasks;
        Rewards = rewards;
        var total = tasks.Sum(t => t.Points);
        if (tasks.Length != 8 || rewards.Length != 3 || total > ushort.MaxValue ||
            tasks.Where((t, i) => t.ID != i + 1 || t.Target == 0 || t.Points == 0).Any() ||
            rewards.Where((r, i) => r.ID != i + 1 || r.Required == 0 || r.Required > total ||
                (i > 0 && r.Required <= rewards[i - 1].Required) || r.HappyTokens == 0 ||
                r.PotionID == 0 || r.PotionCount is 0 or > 9999 || r.InvitationCount > 999999 ||
                (r.InvitationID == 0) != (r.InvitationCount == 0)).Any())
            throw new InvalidDataException("Invalid private activity rules");
        var json = JsonSerializer.SerializeToUtf8Bytes(new { Tasks, Rewards, Fingerprint = 0L });
        Fingerprint = BinaryPrimitives.ReadInt64LittleEndian(SHA256.HashData(json)) & long.MaxValue;
        if (Fingerprint == 0) throw new InvalidDataException("Zero activity fingerprint");
    }

    internal static int[]? Section(PvfArchive pvf, string path, string name)
    {
        if (!pvf.Contains(path)) return null;
        List<int>? values = null;
        bool active = false;
        foreach (var token in pvf.ReadTokens(path))
        {
            if (token.Type == 3)
            {
                active = string.Equals(pvf.ResolveString(token.Value), $"[{name}]", StringComparison.OrdinalIgnoreCase);
                if (!active) continue;
                if (values != null) throw new InvalidDataException("Duplicate section: " + name);
                values = [];
            }
            else if (active)
            {
                if (token.Type != 0) throw new InvalidDataException("Expected integer: " + name);
                values!.Add(token.Value);
            }
        }
        return values?.ToArray();
    }

    public static ActivityCatalog? Load(PvfArchive pvf)
    {
        var t = Section(pvf, Path, "private activity tasks");
        var r = Section(pvf, Path, "private activity rewards");
        if (t == null && r == null) return null;
        if (t?.Length != 24 || r?.Length != 21) throw new InvalidDataException("Incomplete private activity catalog");
        checked
        {
            return new(t.Chunk(3).Select(x => new ActivityTask((ushort)x[0], (ushort)x[1], (ushort)x[2])).ToImmutableArray(),
                r.Chunk(7).Select(x => new ActivityReward((ushort)x[0], (ushort)x[1], (uint)x[2], (uint)x[3],
                    (uint)x[4], (uint)x[5], (uint)x[6])).ToImmutableArray());
        }
    }
}
