using System.Collections.Immutable;
using DfoServer.Game.Dungeons;
using DfoServer.Game.Raids;
using DfoServer.GameWorld.Dungeons;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static class FiendwarEncounterTests
{
    internal static void RunCore()
    {
        int before = Count;
        var reset = new DateTimeOffset(2026, 11, 3, 6, 0, 0, TimeSpan.FromHours(8));
        That(FiendwarRewards.Cycle.Key(reset.AddTicks(-1)) == 20261027 &&
            FiendwarRewards.Cycle.Key(reset) == 20261103 &&
            FiendwarRewards.Cycle.Key(reset.ToUniversalTime()) == 20261103 &&
            FiendwarRewards.Cycle.Key(reset.AddDays(2)) == 20261103,
            "漩涡独立周二06:00周切，跨月与UTC同一瞬间一致，周四不重置");
        foreach (int count in new[] { 1, 2, 3, 4 })
        {
            var scale = new FiendwarCombatScale(Enumerable.Range(1, count).Select(n => (ushort)n));
            That(scale.ScaleHp(1000) == (ulong)(count * 250) && scale.ScaleAttack(100) == (ulong)(40 + count * 15),
                "统一参与人数曲线：" + count);
            That(scale.ScaleHp(ulong.MaxValue) > 0 && scale.ScaleAttack(ulong.MaxValue) > 0 && scale.ScaleHp(0) == 0,
                "缩放大整数不溢出、零值不凭空补伤害");
        }
        Reject<ArgumentException>(() => new FiendwarCombatScale([]), "零参与者不得创建遭遇");
        Reject<ArgumentException>(() => new FiendwarCombatScale([1, 1]), "重复身份不能虚增倍率");
        Reject<ArgumentException>(() => new FiendwarCombatScale([1, 2, 3, 4, 5]), "普通遭遇最多四人");
        foreach (int grade in new[] { 1, 2, 3 })
            foreach (int count in new[] { 1, 2, 3, 4 })
            {
                var scale = new FiendwarCombatScale(Enumerable.Range(1, count).Select(n => (ushort)n), grade: grade);
                That(scale.ScaleHp(1200) == (ulong)(count * 100 * (grade + 2)) &&
                    scale.ScaleDefense(300) == (ulong)(100 * (grade + 2)) &&
                    scale.ScaleAttack(100) == (ulong)(40 + count * 15), "Grade按Lv1线性加HP和防御，攻击不随Grade变化");
            }
        That(new FiendwarCombatScale([1, 2, 3, 4], grade: 3).ScaleHp(ulong.MaxValue) == ulong.MaxValue,
            "升级大生命值在ulong上限钳制，不回绕成小血量");
        Reject<ArgumentException>(() => new FiendwarCombatScale([1], grade: 4), "军团Grade超过三级拒绝");
        Reject<ArgumentException>(() => new FiendwarCombatScale([1], original: true, grade: 2), "原引导不套动态军团升级");
        var clock = DateTimeOffset.FromUnixTimeSeconds(1793410200);
        var instance = Guid.NewGuid();
        var identity = new DungeonRunIdentity(1, 0, 0, instance, 2);
        var encounter = FiendwarEncounter.Create(15, 291100349, 0, clock.AddMinutes(8), [identity], new HashSet<int> { 99 });
        var clear = new DungeonClearFact(identity, 291100349, [Guid.NewGuid()]) { ClearMap = new("boss", new(2, 0), 99, "map/boss.map") };
        That(encounter.Complete(clear, clock) is { AllCompleted: true }, "正式终图死亡事实完成遭遇");
        That(encounter.Complete(clear with { Identity = identity with { Epoch = 1 } }, clock) is null &&
            encounter.Complete(clear with { Identity = identity with { InstanceId = Guid.NewGuid() } }, clock) is null &&
            encounter.Complete(clear with { ClearMap = new("map", new(0, 0), 98, "map/other.map") }, clock) is null &&
            encounter.Complete(clear, clock.AddMinutes(8)) is null, "旧代、旧实例、非终图与过期事实均拒绝");
        var completed = encounter.Complete(clear, clock)!;
        That(completed.Complete(clear, clock)!.Completed.Count == 1 && ReferenceEquals(completed.Scale, encounter.Scale),
            "重复clear不叠加贡献，不重算缩放");
        var shared = new FiendwarCombatScale([1], sharedBoss: true);
        var round = FiendwarBossRound.Create(0, shared, 100, 100, [FiendwarElement.Fire, FiendwarElement.Ice, FiendwarElement.Wind, FiendwarElement.Attribute]);
        That(round.PatternState == 1111, "初始四颗属性球齐全，patternState=1111");
        That(round.CompleteMechanism(FiendwarWorld.Black, FiendwarElement.Ice, clock, TimeSpan.FromSeconds(15), 0) is null,
            "不能冒领对侧分身成果");
        for (int i = 0; i < 3; i++)
            round = round.CompleteMechanism(FiendwarWorld.Black, round.Black.Element!.Value, clock.AddSeconds(i), TimeSpan.FromSeconds(15), 0, otherSideActive: true)!;
        That(round.Black.Stage == FiendwarWorldStage.Waiting && round.White.Stage == FiendwarWorldStage.Mechanism &&
            round.RemainingElements.SetEquals([FiendwarElement.Ice]) && round.PatternState == 10,
            "双队模式下本侧无球但对侧仍持有冰球时进入Waiting(4)等待，patternState动态扣减为0010");
        That(round.AddDamage(FiendwarWorld.Black, 80, clock.AddSeconds(5)) is null, "Waiting等待态不得提前开启输出");
        // 对侧清掉最后一颗球后，双侧同步进入 DamageWindow(9) 并共享 15 秒窗口！
        round = round.CompleteMechanism(FiendwarWorld.White, FiendwarElement.Ice, clock.AddSeconds(10), TimeSpan.FromSeconds(15), 0, otherSideActive: true)!;
        That(round.Black.Stage == FiendwarWorldStage.DamageWindow && round.White.Stage == FiendwarWorldStage.DamageWindow &&
            round.Black.WindowEnd == clock.AddSeconds(25) && round.White.WindowEnd == clock.AddSeconds(25) &&
            round.RemainingElements.IsEmpty && round.PatternState == 0,
            "四球全清后双侧同时释放DamageWindow(9)且patternState归零");
        round = round.AddDamage(FiendwarWorld.Black, 80, clock.AddSeconds(12))!;
        round = round.AddDamage(FiendwarWorld.White, 40, clock.AddSeconds(12))!;
        That(round.Save(FiendwarWorld.Black, clock.AddSeconds(24)) is null && round.Join() is null, "不提前封窗或凭一侧成果过关");
        round = round.Save(FiendwarWorld.Black, clock.AddSeconds(25))!;
        That(round.AddDamage(FiendwarWorld.Black, 10, clock.AddSeconds(25)) is null, "已封存侧不得追加伤害");
        var saved = round.Black;
        round = round.Save(FiendwarWorld.White, clock.AddSeconds(25))!.Join()!;
        That(round.RemainingHp == 40 && round.Join()!.RemainingHp == 40 && ReferenceEquals(round.Scale, shared),
            "原剩余血量20与60均摊40，重复合流不重复扣血，倍率保持");
        // 单队模式：一侧独自连打四球并完成破防结算
        var solo = FiendwarBossRound.Create(0, shared, 100, 100, [FiendwarElement.Fire, FiendwarElement.Ice, FiendwarElement.Wind, FiendwarElement.Attribute]);
        for (int i = 0; i < 4; i++)
            solo = solo.CompleteMechanism(FiendwarWorld.Black, solo.Black.Element!.Value, clock.AddSeconds(i), TimeSpan.FromSeconds(15), 0, otherSideActive: false)!;
        That(solo.Black.Stage == FiendwarWorldStage.DamageWindow && solo.PatternState == 0, "单队连打四球后立即开启破防窗口");
        solo = solo.AddDamage(FiendwarWorld.Black, 65, clock.AddSeconds(5))!.Save(FiendwarWorld.Black, clock.AddSeconds(20))!
            .Join(singleActiveSide: true, activeSide: FiendwarWorld.Black)!;
        That(solo.Joined && solo.RemainingHp == 35, "单队破防结束按本侧剩余血量结算");
        var overflow = round with { Joined = false, RemainingHp = ulong.MaxValue,
            Black = saved with { Damage = ulong.MaxValue }, White = round.White with { Damage = ulong.MaxValue },
            RemainingElements = ImmutableHashSet<FiendwarElement>.Empty };
        That(overflow.Join()!.RemainingHp == 0, "极大生命池均摊不溢出回血");
        Console.WriteLine($"PASS {Count - before} 漩涡遭遇与双世界接力断言");
    }
}
