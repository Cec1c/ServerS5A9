using System.Collections.Immutable;

namespace DfoServer.Game.Fame;

internal static class FameCalculator
{
    // Nonnegative arithmetic saturates at the largest value representable by the snapshot contract.
    static int Add(int a, int b) => (int)Math.Min(int.MaxValue, (long)a + b);
    static int Multiply(int a, int b) => (int)Math.Min(int.MaxValue, (long)a * b);
    static int Round(double value) => (int)Math.Min(int.MaxValue, Math.Round(value, MidpointRounding.AwayFromZero));

    static int Growth(int level, ImmutableArray<int> table, int step)
    {
        int last = table.Length - 1;
        return level <= last ? table[Math.Max(level, 0)] : Add(table[last], Multiply(level-last, step));
    }

    static int Base(FameEquipment e, EquipmentRules r)
    {
        int points = (e.Title ? r.TitleRarityBase : r.RarityBase).GetValueOrDefault(e.Rarity);
        if (!e.Title && e.MinimumLevel > 0)
        {
            double factor = r.LevelMinFactor + (1-r.LevelMinFactor)*Math.Min(e.MinimumLevel,r.LevelCap)/r.LevelCap;
            points = Round(points*factor);
        }
        return Add(points, Round(Math.Clamp(e.Grade,0,r.GradeCap)*r.GradeWeight));
    }

    static int Craft(FameEquipment e, CraftRules r)
    {
        var (table, step) = (e.Weapon, e.Amplified) switch {
            (true,true) => (r.WeaponAmplify,r.WeaponAmplifyStepAfter),
            (true,false) => (r.WeaponReinforce,r.WeaponReinforceStepAfter),
            (false,true) => (r.ArmorAmplify,r.ArmorAmplifyStepAfter),
            _ => (r.ArmorReinforce,r.ArmorReinforceStepAfter)
        };
        int points = Growth(e.Upgrade, table, step);
        return e.Weapon ? Add(points, Growth(e.Forge,r.WeaponForge,r.WeaponForgeStepAfter)) : points;
    }

    static int Enchant(FameEnchant e, EnchantRules r) => e.Id <= 0 ? 0 :
        Add(r.RarityBase.GetValueOrDefault(e.Rarity), Multiply(Math.Clamp(e.Upgrade,0,r.MaxUpgrade),r.UpgradeStep));

    static int Emblems(IReadOnlyList<FameStone>? stones, EmblemRules r)
    {
        int points = 0;
        foreach (var stone in stones ?? [])
            if (stone.Id > 0) points = Add(points, stone.Platinum ? r.PlatinumScore : r.RarityBase.GetValueOrDefault(stone.Rarity));
        return points;
    }

    static (int Points, int Emblems) Avatars(FameInput input, FameRules rules)
    {
        var r = rules.Avatar;
        int points = 0, emblems = 0, parts = 0, sky = 0;
        var slots = new HashSet<int>();
        foreach (var v in input.Avatars)
        {
            if (v.Id <= 0 || v.Slot is < 0 or > 10 || !slots.Add(v.Slot)) continue;
            bool rare = v.Sky || v.Grade >= 3;
            int value = v.Slot switch {
                8 => rare ? r.SkinRare : r.SkinNormal,
                9 => r.AuraRarityBase.GetValueOrDefault(v.Rarity),
                10 => rare ? r.WeaponAvatarRare : r.WeaponAvatarNormal,
                _ when v.Sky => r.RareSkySlot,
                _ when v.Grade >= 2 => r.AdvancedSlot,
                _ => r.NormalSlot
            };
            points = Add(points,value);
            emblems = Add(emblems,Emblems(v.Emblems,rules.Emblem));
            if (v.Slot < 8) { parts++; if (v.Sky) sky++; }
        }
        int bonus = parts switch {
            8 when sky == 8 || input.Sky8Complete => r.Sky8SetBonus,
            8 => r.Full8SetBonus, >= 5 => r.Part5SetBonus, _ => 0
        };
        return (Add(points,bonus),emblems);
    }

    static int Pet(FamePet p, PetRules r)
    {
        int points = Add(r.RarityBase.GetValueOrDefault(p.Rarity),Multiply(Math.Clamp(p.Level,0,r.LevelCap),r.LevelWeight));
        var colors = new HashSet<string>();
        foreach (var a in p.Artifacts ?? [])
        {
            string color = a.Color.Trim().ToLowerInvariant();
            if (a.Id > 0 && color is ("red" or "blue" or "green") && colors.Add(color))
                points = Add(points,r.ArtifactRarityBase.GetValueOrDefault(a.Rarity));
        }
        return points;
    }

    static int Medal(FameMedal m, MedalRules r)
    {
        int points = Add(r.RarityBase.GetValueOrDefault(m.Rarity),Growth(m.Upgrade,r.Reinforce,r.ReinforceStepAfter));
        foreach (var gem in (m.Gems ?? []).Where(g => g.Id > 0).Take(4))
            points = Add(points,r.GemRarityBase.GetValueOrDefault(gem.Rarity));
        return points;
    }

    public static FameSnapshot Calculate(FameInput input, FameRules rules)
    {
        int equipment = 0, craft = 0, enchant = 0, pet = 0;
        var (avatar, emblem) = Avatars(input, rules);
        var sets = new Dictionary<int,int>();
        foreach (var e in input.Equipment)
        {
            if (e.Id <= 0) continue;
            equipment = Add(equipment,Base(e,rules.Equipment));
            craft = Add(craft,Craft(e,rules.Craft));
            enchant = Add(enchant,Enchant(e.Enchant,rules.Enchant));
            emblem = Add(emblem,Emblems(e.Emblems,rules.Emblem));
            if (e.SetId > 0) sets[e.SetId] = sets.GetValueOrDefault(e.SetId) + 1;
        }
        foreach (int count in sets.Values)
        {
            var tier = rules.Equipment.SetBonusByPieces.Where(p => p.Key <= count).OrderByDescending(p => p.Key).FirstOrDefault();
            equipment = Add(equipment,tier.Value);
        }
        if (input.Pet is { Id: > 0 } p)
        {
            pet = Pet(p,rules.Pet);
            enchant = Add(enchant,Enchant(p.Enchant,rules.Enchant));
        }
        int medal = input.Medal is { Id: > 0 } m ? Medal(m,rules.Medal) : 0;
        int collect = 0;
        foreach (var box in input.Boxes)
        {
            int points = 0;
            foreach (var bead in box.Where(b => b.Id > 0).Take(rules.CollectBox.MaxBeadsPerBox))
                points = Add(points,rules.CollectBox.BeadRarityBase.GetValueOrDefault(bead.Rarity));
            collect = Math.Max(collect,points);
        }
        int core = Add(Add(equipment,craft),Add(enchant,emblem));
        int other = Add(Add(avatar,pet),Add(medal,collect));
        int total = Add(core,other);
        int rank = rules.RankThresholds.Count(t => t <= total);
        return new(equipment,craft,enchant,emblem,avatar,pet,medal,collect,core,other,total,rank,rules.RankNames[rank]);
    }
}
