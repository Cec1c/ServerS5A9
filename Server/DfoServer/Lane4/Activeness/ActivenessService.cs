using System.Collections.Immutable;
using DfoServer.GameWorld.Activeness;

namespace DfoServer.Game.Activeness;

internal static class ActivityProgress
{
    public static int Day(DateTimeOffset now)
    {
        var day = now.ToOffset(TimeSpan.FromHours(8)).AddHours(-6);
        return day.Year * 10000 + day.Month * 100 + day.Day;
    }

    // Order follows the four explicit same-day Go migrations present in the release ELF.
    static readonly long[] Versions = [7377709129766840788, 6495276099522868119, 7935271219541804260,
        1431611285434854666, 45904711077009448];
    static ActivityCatalog Historical(int version, ActivityCatalog release)
    {
        var tasks = release.Tasks.ToArray();
        var rewards = release.Rewards.ToArray();
        if (version < 4) tasks[5] = tasks[5] with { Target = 100 };
        if (version < 3) tasks[4] = tasks[4] with { Points = 10 };
        if (version < 2) rewards[0] = rewards[0] with { InvitationID = 0, InvitationCount = 0 };
        if (version == 0)
        {
            for (int i = 0; i < tasks.Length; i++) tasks[i] = tasks[i] with { Points = (ushort)(i == 3 ? 100 : 20) };
            rewards[1] = rewards[1] with { HappyTokens = 2500 };
            rewards[2] = rewards[2] with { HappyTokens = 3500 };
        }
        return new(tasks.ToImmutableArray(), rewards.ToImmutableArray());
    }

    public static ActivityView Restore(ActivityCatalog current, int day, long fingerprint, ushort[] progress,
        byte claimed, ref byte preserved)
    {
        if (progress.Length != 8 || claimed > 7 || (preserved & ~claimed) != 0)
            throw new InvalidDataException("Invalid activity state");
        int old = Array.IndexOf(Versions, fingerprint);
        ActivityCatalog original = current;
        if (fingerprint != current.Fingerprint)
        {
            if (old < 0 || current.Fingerprint != Versions[4]) throw new ActivityException(ActivityStatus.Stale);
            original = Historical(old, current);
            if (fingerprint != original.Fingerprint) throw new InvalidDataException("Unknown historical rules");
        }
        var previous = new ActivityView(original, day, progress, claimed);
        int validateClaims = claimed & ~preserved;
        if (progress.Where((n, i) => n > original.Tasks[i].Target).Any() ||
            original.Rewards.Where((r, i) => (validateClaims & (1 << i)) != 0 && previous.Points < r.Required).Any())
            throw new InvalidDataException("Impossible activity state");
        if (fingerprint != current.Fingerprint)
        {
            if (old < 3) progress[4] = 0;
            progress[5] = Math.Min(progress[5], current.Tasks[5].Target);
            preserved = claimed;
        }
        return new(current, day, progress, claimed);
    }
}
