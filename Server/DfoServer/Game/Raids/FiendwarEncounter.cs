using System.Collections.Immutable;
using DfoServer.Game.Dungeons;

namespace DfoServer.Game.Raids;

// 参与者在遭遇创建时冻结；离线、换边与重连都不重新计算这一生命池的倍率。
internal sealed record FiendwarCombatScale
{
    public ImmutableArray<ushort> Participants { get; }
    public int HpPercent { get; }
    public int AttackPercent { get; }
    public int Grade { get; }
    public float GradeMultiplier => (Grade + 2) / 3f;
    public float HpMultiplier => HpPercent / 100f * GradeMultiplier;
    public FiendwarCombatScale(IEnumerable<ushort> participants, bool sharedBoss = false, bool original = false, int grade = 1)
    {
        Participants = participants.Order().ToImmutableArray();
        if (Participants.Length < 1 || Participants.Length > (sharedBoss ? 8 : 4) ||
            Participants.Distinct().Count() != Participants.Length || grade is < 1 or > 3 || (original || sharedBoss) && grade != 1)
            throw new ArgumentException("漩涡遭遇参与者无效", nameof(participants));
        int count = Math.Min(4, Participants.Length);
        HpPercent = original ? 100 : count * 25;
        AttackPercent = original ? 100 : 40 + count * 15;
        Grade = grade;
    }
    public ulong ScaleHp(ulong original) => Scale(original, (uint)(HpPercent * (Grade + 2)), 300);
    public ulong ScaleDefense(ulong original) => Scale(original, (uint)(Grade + 2), 3);
    public ulong ScaleAttack(ulong original) => original == 0 ? 0 : Math.Max(1UL, (ulong)((UInt128)original * (uint)AttackPercent / 100));
    static ulong Scale(ulong original, uint numerator, uint denominator)
    {
        if (original == 0) return 0;
        var scaled = (UInt128)original * numerator / denominator;
        return scaled > ulong.MaxValue ? ulong.MaxValue : Math.Max(1UL, (ulong)scaled);
    }
}

internal sealed record FiendwarEncounter(Guid Instance, int Area, int Dungeon, int MazeOrdinal,
    FiendwarCombatScale Scale, DateTimeOffset Deadline, ImmutableDictionary<ushort, DungeonRunIdentity> Runs,
    ImmutableHashSet<int> TerminalMaps, ImmutableHashSet<ushort> Completed)
{
    internal static FiendwarEncounter Create(int area, int dungeon, int mazeOrdinal, DateTimeOffset deadline,
        IReadOnlyList<DungeonRunIdentity> runs, IReadOnlySet<int> terminalMaps, FiendwarCombatScale? sharedScale = null)
    {
        if (area < 0 || dungeon <= 0 || mazeOrdinal < 0 || runs.Count is < 1 or > 4 ||
            runs.Select(r => r.CharacterId).Distinct().Count() != runs.Count ||
            runs.Select(r => r.InstanceId).Distinct().Count() != 1 || runs[0].InstanceId == Guid.Empty ||
            runs.Any(r => r.Epoch < 0) || terminalMaps.Count == 0 || terminalMaps.Any(id => id < 0))
            throw new ArgumentException("漩涡正式遭遇身份无效", nameof(runs));
        var scale = sharedScale ?? new FiendwarCombatScale(runs.Select(r => r.CharacterId));
        if (runs.Any(r => !scale.Participants.Contains(r.CharacterId)))
            throw new ArgumentException("正式副本成员不属于冻结遭遇", nameof(runs));
        return new(runs[0].InstanceId, area, dungeon, mazeOrdinal, scale, deadline,
            runs.ToImmutableDictionary(r => r.CharacterId), terminalMaps.ToImmutableHashSet(), ImmutableHashSet<ushort>.Empty);
    }
    internal bool Accepts(DungeonClearFact fact, DateTimeOffset now) => now < Deadline &&
        fact.DungeonId == Dungeon && Runs.TryGetValue(fact.Identity.CharacterId, out var original) &&
        original.CharacterId == fact.Identity.CharacterId && original.InstanceId == fact.Identity.InstanceId &&
        original.QuestId == fact.Identity.QuestId && original.TaskAttempt == fact.Identity.TaskAttempt && fact.Identity.Epoch >= original.Epoch &&
        fact.ClearMap is { } map && TerminalMaps.Contains(map.Id) && fact.ConfirmedDeathEvents.Count > 0 &&
        fact.ConfirmedDeathEvents.All(id => id != Guid.Empty);
    internal FiendwarEncounter? Complete(DungeonClearFact fact, DateTimeOffset now) =>
        Accepts(fact, now) ? this with { Completed = Completed.Add(fact.Identity.CharacterId) } : null;
    internal bool AllCompleted => Completed.Count == Runs.Count;
}

internal enum FiendwarWorld : byte { Black, White }
internal enum FiendwarElement : byte { Fire, Ice, Wind, Attribute }
// Waiting=4（共享池只剩对侧手里最后一球，等待对侧击破后统一释放双9破防）；
// DamageWindow=9（四球全清，双侧同步进入15秒破防输出）；Saved=窗口结束保存伤害。
internal enum FiendwarWorldStage { Mechanism, Waiting, DamageWindow, Saved }
internal sealed record FiendwarWorldProgress(FiendwarWorld World, FiendwarElement? Element,
    FiendwarWorldStage Stage, DateTimeOffset? WindowEnd = null, ulong Damage = 0);

// 双世界共享一个生命池与四颗属性球（对齐 90 版 fiendwar_battle.go:746-922）：
// - boss pattern state 按十进制四位编码剩余球：千位=水晶(Attribute/5)、百位=火(Fire/6)、十位=冰(Ice/7)、个位=风(Wind/8)；
// - 单侧无球但对侧还在打最后一球时置 Waiting(4) 等待，四球全清后双侧同时进入 DamageWindow(9)；
// - 破防结束双侧剩余血量向下取整均摊，未归零则在副本内重开新一轮；单队挑战时允许一侧打完四球并独立结算。
internal sealed record FiendwarBossRound(Guid Id, int Ordinal, FiendwarCombatScale Scale, ulong MaxHp, ulong RemainingHp,
    FiendwarWorldProgress Black, FiendwarWorldProgress White, bool Joined = false)
{
    public ImmutableHashSet<FiendwarElement> RemainingElements { get; init; } = Enum.GetValues<FiendwarElement>().ToImmutableHashSet();
    public int PatternState =>
        (RemainingElements.Contains(FiendwarElement.Attribute) ? 1000 : 0) +
        (RemainingElements.Contains(FiendwarElement.Fire) ? 100 : 0) +
        (RemainingElements.Contains(FiendwarElement.Ice) ? 10 : 0) +
        (RemainingElements.Contains(FiendwarElement.Wind) ? 1 : 0);

    internal static FiendwarBossRound Create(int ordinal, FiendwarCombatScale scale, ulong maxHp, ulong remainingHp,
        IReadOnlyList<FiendwarElement> order)
    {
        if (ordinal < 0 || maxHp == 0 || remainingHp > maxHp || order.Count != 4 || order.Distinct().Count() != 4 ||
            order.Any(element => !Enum.IsDefined(element))) throw new ArgumentException("罗什轮次定义无效", nameof(order));
        return new(Guid.NewGuid(), ordinal, scale, maxHp, remainingHp,
            new(FiendwarWorld.Black, order[0], FiendwarWorldStage.Mechanism),
            new(FiendwarWorld.White, order[1], FiendwarWorldStage.Mechanism));
    }
    internal FiendwarWorldProgress Side(FiendwarWorld side) => side == FiendwarWorld.Black ? Black : White;
    internal FiendwarBossRound? CompleteMechanism(FiendwarWorld side, FiendwarElement element, DateTimeOffset now,
        TimeSpan originalWindow, int nextChoice, bool otherSideActive = true)
    {
        var progress = Side(side);
        if (Joined || progress.Stage != FiendwarWorldStage.Mechanism || progress.Element != element ||
            !RemainingElements.Contains(element) || originalWindow <= TimeSpan.Zero) return null;
        var remaining = RemainingElements.Remove(element);
        var otherWorld = side == FiendwarWorld.Black ? FiendwarWorld.White : FiendwarWorld.Black;
        var other = Side(otherWorld);

        // 四颗属性球全部击破：一次性同步释放双侧 DamageWindow(9)，避免等待侧滞留在 4！
        if (remaining.IsEmpty)
        {
            var windowEnd = now + originalWindow;
            var nextOwn = progress with { Element = null, Stage = FiendwarWorldStage.DamageWindow, WindowEnd = windowEnd };
            var nextOther = other.Stage == FiendwarWorldStage.Saved
                ? other
                : other with { Element = null, Stage = FiendwarWorldStage.DamageWindow, WindowEnd = windowEnd };
            return side == FiendwarWorld.Black
                ? this with { Black = nextOwn, White = nextOther, RemainingElements = remaining }
                : this with { White = nextOwn, Black = nextOther, RemainingElements = remaining };
        }

        // 双队时避开对侧正在打的那颗球；单队时（对侧无人）允许继续把剩余全部球都领完。
        var available = remaining.Where(e => !otherSideActive || other.Stage != FiendwarWorldStage.Mechanism || e != other.Element)
            .Order().ToArray();
        if (nextChoice < 0 || available.Length > 0 && nextChoice >= available.Length) return null;
        if (available.Length == 0)
        {
            // 仅剩对侧手里最后一球：本侧进入 Waiting(4) 等待，不得抢先开启 9 破防。
            var waiting = progress with { Element = null, Stage = FiendwarWorldStage.Waiting, WindowEnd = null };
            return side == FiendwarWorld.Black
                ? this with { Black = waiting, RemainingElements = remaining }
                : this with { White = waiting, RemainingElements = remaining };
        }

        var nextElement = available[nextChoice];
        progress = progress with { Element = nextElement };
        // 单队模式下如果抢领了原本预分配给无人对侧的球，顺手清掉对侧占位避免冲突。
        if (!otherSideActive && other.Stage == FiendwarWorldStage.Mechanism && other.Element == nextElement)
        {
            var otherFallback = remaining.Where(e => e != nextElement).Order().FirstOrDefault();
            other = remaining.Count > 1
                ? other with { Element = otherFallback }
                : other with { Element = null, Stage = FiendwarWorldStage.Waiting };
        }
        return side == FiendwarWorld.Black
            ? this with { Black = progress, White = other, RemainingElements = remaining }
            : this with { White = progress, Black = other, RemainingElements = remaining };
    }
    internal FiendwarBossRound OpenWindow(FiendwarWorld side, DateTimeOffset now, TimeSpan originalWindow)
    {
        if (Joined || originalWindow <= TimeSpan.Zero || Side(side) is not { Stage: FiendwarWorldStage.Mechanism or FiendwarWorldStage.Waiting, Element: null })
            throw new InvalidOperationException("罗什本侧输出窗口不可开启");
        var progress = Side(side) with { Stage = FiendwarWorldStage.DamageWindow, WindowEnd = now + originalWindow };
        return side == FiendwarWorld.Black ? this with { Black = progress } : this with { White = progress };
    }
    internal FiendwarBossRound? AddDamage(FiendwarWorld side, ulong damage, DateTimeOffset now)
    {
        var progress = Side(side);
        if (Joined || progress.Stage != FiendwarWorldStage.DamageWindow || progress.WindowEnd is not { } end || now >= end) return null;
        ulong available = RemainingHp - Math.Min(RemainingHp, progress.Damage);
        progress = progress with { Damage = progress.Damage + Math.Min(available, damage) };
        return side == FiendwarWorld.Black ? this with { Black = progress } : this with { White = progress };
    }
    internal FiendwarBossRound? Save(FiendwarWorld side, DateTimeOffset now)
    {
        var progress = Side(side);
        if (Joined || progress.Stage != FiendwarWorldStage.DamageWindow || progress.WindowEnd is not { } end || now < end) return null;
        progress = progress with { Stage = FiendwarWorldStage.Saved };
        return side == FiendwarWorld.Black ? this with { Black = progress } : this with { White = progress };
    }
    internal FiendwarBossRound? Join(bool singleActiveSide = false, FiendwarWorld activeSide = FiendwarWorld.Black)
    {
        if (Joined) return this;
        if (!RemainingElements.IsEmpty) return null;
        if (singleActiveSide)
        {
            var solo = Side(activeSide);
            if (solo.Stage != FiendwarWorldStage.Saved) return null;
            ulong soloRemaining = RemainingHp - Math.Min(RemainingHp, solo.Damage);
            return this with
            {
                Black = Black with { Stage = FiendwarWorldStage.Saved, Damage = solo.Damage },
                White = White with { Stage = FiendwarWorldStage.Saved, Damage = solo.Damage },
                RemainingHp = soloRemaining,
                Joined = true
            };
        }
        if (Black.Stage != FiendwarWorldStage.Saved || White.Stage != FiendwarWorldStage.Saved) return null;
        // 原双侧剩余血量均摊并向下取整（含 0% & 1% 均摊为 0%），不能把两边伤害直接相加而将难度减半。
        ulong black = RemainingHp - Math.Min(RemainingHp, Black.Damage), white = RemainingHp - Math.Min(RemainingHp, White.Damage);
        return this with { RemainingHp = (ulong)(((UInt128)black + white) / 2), Joined = true };
    }
}
