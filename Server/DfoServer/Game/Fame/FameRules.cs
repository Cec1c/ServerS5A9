using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace DfoServer.Game.Fame;

// Defaults match the accepted six-session configuration. Decode and normalize once per configured ruleset.
public sealed class FameRules
{
    public static FameRules Default { get; } = Parse("{}");

    public static FameRules Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Default;
        try { return Parse(File.ReadAllText(path)); }
        catch (FileNotFoundException) { return Default; }
        catch (DirectoryNotFoundException) { return Default; }
    }

    public static FameRules Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new(new RuleSection(document.RootElement));
    }

    internal int Version { get; }
    internal ImmutableArray<int> RankThresholds { get; }
    internal ImmutableArray<string> RankNames { get; }
    internal EquipmentRules Equipment { get; }
    internal CraftRules Craft { get; }
    internal EnchantRules Enchant { get; }
    internal EmblemRules Emblem { get; }
    internal AvatarRules Avatar { get; }
    internal PetRules Pet { get; }
    internal MedalRules Medal { get; }
    internal CollectBoxRules CollectBox { get; }

    FameRules(RuleSection root)
    {
        Version = root.Positive("Version", 1);
        int[] defaults = [2500, 5000, 7500, 10000, 12500, 14500];
        string[] names = ["探索", "开拓", "无畏", "征服", "战绝", "英杰", "武炼"];
        int[] thresholds = root.Read("RankThresholds", defaults);
        RankThresholds = thresholds.Length == 6 && thresholds[0] > 0 &&
            thresholds.Zip(thresholds.Skip(1)).All(p => p.First < p.Second) ? [..thresholds] : [..defaults];
        string[] labels = root.Read("RankNames", names);
        RankNames = labels.Length == 7 && labels.All(label => !string.IsNullOrWhiteSpace(label)) ? [..labels] : [..names];
        Equipment = new(root.Section("Equipment"));
        Craft = new(root.Section("Craft"));
        Enchant = new(root.Section("Enchant"));
        Emblem = new(root.Section("Emblem"));
        Avatar = new(root.Section("Avatar"));
        Pet = new(root.Section("Pet"));
        Medal = new(root.Section("Medal"));
        CollectBox = new(root.Section("CollectBox"));
    }
}

internal readonly struct RuleSection
{
    readonly JsonElement value;
    public RuleSection(JsonElement value)
    {
        if (value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object))
            throw new JsonException("A fame rule section must be an object.");
        this.value = value;
    }

    JsonElement Field(string name)
    {
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var property in value.EnumerateObject().Reverse())
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        return default;
    }

    public RuleSection Section(string name) => new(Field(name));

    public T Read<T>(string name, T fallback)
    {
        var field = Field(name);
        return field.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? fallback :
            field.Deserialize<T>() ?? fallback;
    }

    public double Finite(string name, double fallback)
    {
        double number = Read(name, fallback);
        return double.IsFinite(number) ? number : throw new JsonException(name + " exceeds the supported range.");
    }

    public int Score(string name, int fallback) => Math.Max(0, Read(name, fallback));
    public int Positive(string name, int fallback)
    {
        int value = Read(name, fallback);
        return value > 0 ? value : fallback;
    }

    public ImmutableArray<int> Table(string name, int[] fallback)
    {
        var values = Read(name, fallback);
        if (values.Length == 0) values = fallback;
        return values.Select((v,i) => i == 0 ? 0 : Math.Max(0,v)).ToImmutableArray();
    }

    public FrozenDictionary<int,int> Rarity(string name, int[] defaults) =>
        Map(name, Enumerable.Range(0,defaults.Length).ToDictionary(i => i,i => defaults[i]), sets:false);

    public FrozenDictionary<int,int> Map(string name, Dictionary<int,int> defaults, bool sets)
    {
        var field = Field(name);
        if (field.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            if (field.ValueKind != JsonValueKind.Object) throw new JsonException(name + " must be a score map.");
            foreach (var p in field.EnumerateObject())
            {
                if (!int.TryParse(p.Name, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int key) ||
                    p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetInt32(out int points))
                    throw new JsonException(name + " requires integer keys and scores.");
                if (sets ? key > 0 : key is >= 0 and <= 6) defaults[key] = Math.Max(0,points);
            }
        }
        return defaults.ToFrozenDictionary();
    }
}

internal sealed class EquipmentRules(RuleSection config)
{
    public FrozenDictionary<int,int> RarityBase { get; } = config.Rarity(nameof(RarityBase), [70, 120, 180, 245, 360, 270, 315]);
    public FrozenDictionary<int,int> TitleRarityBase { get; } = config.Rarity(nameof(TitleRarityBase), [60, 110, 180, 280, 400, 280, 350]);
    public double LevelMinFactor { get; } = Math.Clamp(config.Finite(nameof(LevelMinFactor), 0.4), 0, 1);
    public int LevelCap { get; } = config.Positive(nameof(LevelCap), 90);
    public double GradeWeight { get; } = Math.Max(0, config.Finite(nameof(GradeWeight), 0.35));
    public int GradeCap { get; } = config.Score(nameof(GradeCap), 100);
    public FrozenDictionary<int,int> SetBonusByPieces { get; } = config.Map(nameof(SetBonusByPieces), new() { [2]=60, [3]=140, [5]=280, [6]=320, [9]=420 }, sets:true);
}

internal sealed class CraftRules(RuleSection config)
{
    public ImmutableArray<int> ArmorReinforce { get; } = config.Table(nameof(ArmorReinforce), [0, 8, 16, 25, 35, 46, 58, 72, 88, 106, 125, 155, 195, 240, 290, 345]);
    public int ArmorReinforceStepAfter { get; } = config.Score(nameof(ArmorReinforceStepAfter), 60);
    public ImmutableArray<int> WeaponReinforce { get; } = config.Table(nameof(WeaponReinforce), [0, 12, 24, 38, 54, 72, 92, 115, 145, 180, 220, 280, 360, 455, 560, 675]);
    public int WeaponReinforceStepAfter { get; } = config.Score(nameof(WeaponReinforceStepAfter), 120);
    public ImmutableArray<int> ArmorAmplify { get; } = config.Table(nameof(ArmorAmplify), [0, 14, 28, 44, 62, 82, 104, 128, 154, 182, 210, 260, 320, 390, 470, 560]);
    public int ArmorAmplifyStepAfter { get; } = config.Score(nameof(ArmorAmplifyStepAfter), 95);
    public ImmutableArray<int> WeaponAmplify { get; } = config.Table(nameof(WeaponAmplify), [0, 18, 36, 56, 78, 104, 132, 164, 200, 240, 285, 360, 450, 555, 670, 800]);
    public int WeaponAmplifyStepAfter { get; } = config.Score(nameof(WeaponAmplifyStepAfter), 135);
    public ImmutableArray<int> WeaponForge { get; } = config.Table(nameof(WeaponForge), [0, 20, 42, 68, 98, 132, 170, 215, 270]);
    public int WeaponForgeStepAfter { get; } = config.Score(nameof(WeaponForgeStepAfter), 55);
}

internal sealed class EnchantRules(RuleSection config)
{
    public FrozenDictionary<int,int> RarityBase { get; } = config.Rarity(nameof(RarityBase), [20, 35, 55, 80, 120, 80, 105]);
    public int UpgradeStep { get; } = config.Score(nameof(UpgradeStep), 12);
    public int MaxUpgrade { get; } = config.Score(nameof(MaxUpgrade), 5);
}

internal sealed class EmblemRules(RuleSection config)
{
    public FrozenDictionary<int,int> RarityBase { get; } = config.Rarity(nameof(RarityBase), [15, 25, 40, 60, 80, 60, 80]);
    public int PlatinumScore { get; } = config.Score(nameof(PlatinumScore), 115);
}

internal sealed class AvatarRules(RuleSection config)
{
    public int NormalSlot { get; } = config.Score(nameof(NormalSlot), 45);
    public int AdvancedSlot { get; } = config.Score(nameof(AdvancedSlot), 75);
    public int RareSkySlot { get; } = config.Score(nameof(RareSkySlot), 115);
    public int SkinNormal { get; } = config.Score(nameof(SkinNormal), 75);
    public int SkinRare { get; } = config.Score(nameof(SkinRare), 100);
    public FrozenDictionary<int,int> AuraRarityBase { get; } = config.Rarity(nameof(AuraRarityBase), [60, 90, 120, 150, 150, 150, 150]);
    public int WeaponAvatarNormal { get; } = config.Score(nameof(WeaponAvatarNormal), 80);
    public int WeaponAvatarRare { get; } = config.Score(nameof(WeaponAvatarRare), 110);
    public int Sky8SetBonus { get; } = config.Score(nameof(Sky8SetBonus), 240);
    public int Full8SetBonus { get; } = config.Score(nameof(Full8SetBonus), 120);
    public int Part5SetBonus { get; } = config.Score(nameof(Part5SetBonus), 60);
}

internal sealed class PetRules(RuleSection config)
{
    public FrozenDictionary<int,int> RarityBase { get; } = config.Rarity(nameof(RarityBase), [120, 200, 320, 460, 620, 460, 560]);
    public int LevelWeight { get; } = config.Score(nameof(LevelWeight), 3);
    public int LevelCap { get; } = config.Positive(nameof(LevelCap), 50);
    public FrozenDictionary<int,int> ArtifactRarityBase { get; } = config.Rarity(nameof(ArtifactRarityBase), [40, 70, 110, 160, 220, 160, 200]);
}

internal sealed class MedalRules(RuleSection config)
{
    public FrozenDictionary<int,int> RarityBase { get; } = config.Rarity(nameof(RarityBase), [40, 75, 120, 180, 300, 180, 260]);
    public ImmutableArray<int> Reinforce { get; } = config.Table(nameof(Reinforce), [0, 12, 26, 42, 60, 82, 108, 140, 178, 220, 268, 320, 380]);
    public int ReinforceStepAfter { get; } = config.Score(nameof(ReinforceStepAfter), 60);
    public FrozenDictionary<int,int> GemRarityBase { get; } = config.Rarity(nameof(GemRarityBase), [25, 45, 70, 100, 140, 100, 125]);
}

internal sealed class CollectBoxRules(RuleSection config)
{
    public FrozenDictionary<int,int> BeadRarityBase { get; } = config.Rarity(nameof(BeadRarityBase), [25, 35, 45, 60, 85, 60, 75]);
    public int MaxBeadsPerBox { get; } = config.Score(nameof(MaxBeadsPerBox), 10);
}
