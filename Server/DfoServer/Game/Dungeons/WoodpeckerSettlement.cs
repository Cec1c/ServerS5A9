using System.Diagnostics;

namespace DfoServer.Game.Dungeons
{
    internal sealed partial class SinglePlayerDungeonRun
    {
        internal DateTimeOffset WoodpeckerStarted { get; } = DateTimeOffset.UtcNow;
        readonly long woodpeckerStartTicks = Stopwatch.GetTimestamp();
        internal DateTimeOffset? WoodpeckerFinished { get; private set; }
        void MarkWoodpeckerClear() =>
            WoodpeckerFinished ??= WoodpeckerStarted + Stopwatch.GetElapsedTime(woodpeckerStartTicks);
    }
}
