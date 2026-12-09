using System.Collections.Immutable;
using PvfLib;

namespace DfoServer.GameWorld.Items;

// 成长券资源在 95 中是武器。normal 行使用武器的失败权重、惩罚和等级费用列。
internal sealed record GrowthReinforcementRules(AmplifyUpgradeRules Base, ImmutableArray<float> WeaponCostWeights,
    ImmutableArray<AmplifyUpgradeStep> NonWeaponSteps)
{
    public int Gold(ItemTemplate item, byte level) =>
        checked((int)Math.Floor(Base.Gold(item) * (double)WeaponCostWeights[Math.Min((int)level, 18)] + 0.5));

    public static GrowthReinforcementRules Read(PvfTokenDocument doc, Func<int, string> resolve)
    {
        var rules = AmplifyUpgradeCatalog.Parse(doc, resolve, reinforce: true);
        var sections = doc.Sections.Where(s => s.Name == "cost weight by upgrade level").ToArray();
        if (sections.Length != 1) throw new InvalidDataException("强化等级费用表缺失或重复");
        var values = AmplificationFiles.Numbers(sections[0]);
        if (values.Length % 3 != 0) throw new InvalidDataException("强化等级费用行不完整");
        var weights = Enumerable.Repeat(float.NaN, 19).ToArray();
        for (int i = 0; i < values.Length; i += 3)
        {
            float key = values[i], weight = values[i + 1];
            if (!float.IsFinite(key) || key < 0 || key != Math.Truncate(key) ||
                !float.IsFinite(weight) || weight <= 0) throw new InvalidDataException("强化等级费用无效");
            if (key > 18) continue;
            if (!float.IsNaN(weights[(int)key])) throw new InvalidDataException("强化等级费用重复");
            weights[(int)key] = weight;
        }
        if (weights.Any(float.IsNaN)) throw new InvalidDataException("强化等级费用不全");
        // normal 的每行共 24 列，武器与非武器各有独立失败权重和惩罚。
        var table = doc.Sections.Where(s => s.Name == "table").SelectMany(s => s.Children)
            .Single(s => s.Name == "table type" && s.Values.Length > 0 && s.Values[0].Type == 6 && resolve(s.Values[0].Value) == "normal");
        var other = ImmutableArray.CreateBuilder<AmplifyUpgradeStep>(rules.Steps.Length);
        for (int level = 0; level < rules.Steps.Length; level++)
        {
            int start = 1 + 24 * level;
            var failure = table.Values[start + 9];
            var penalty = table.Values[start + 12];
            var loss = table.Values[start + 13];
            if (failure.Type != 0 || failure.Value is < 0 or > 100000 || penalty.Type != 0 || penalty.Value is < 1 or > 3 ||
                loss.Type != 0 || loss.Value is < 0 or > 255)
                throw new InvalidDataException("非武器强化失败权重或惩罚无效");
            other.Add(rules.Steps[level] with { FailureWeight = failure.Value, PenaltyType = (byte)penalty.Value, PenaltyValue = loss.Value });
        }
        return new(rules, [.. weights], other.MoveToImmutable());
    }
}
