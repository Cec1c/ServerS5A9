using DfoServer.GameWorld.Activeness;

namespace DfoServer.Game.Activeness;

internal enum ActivityStatus : ushort { Ok, Owner, NotReady, Stale, Failed = 5 }
internal sealed class ActivityException(ActivityStatus status, Exception? cause = null) : Exception(status.ToString(), cause)
{
    public ActivityStatus Status { get; } = status;
}
internal readonly record struct ActivityRequest(ushort Claim, ushort Character, uint Day, long Fingerprint, ulong Generation, uint Nonce);
internal sealed record ActivityView(ActivityCatalog Catalog, int Day, ushort[] Progress, byte Claimed, bool Replayed = false)
{
    public ushort Points => checked((ushort)Catalog.Tasks.Where((t, i) => Progress[i] == t.Target).Sum(t => t.Points));
}

