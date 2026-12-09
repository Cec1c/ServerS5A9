namespace DfoServer.Game.Fame;

public sealed record FameSnapshot(
    int Equipment, int Craft, int Enchant, int Emblem,
    int Avatar, int Pet, int Medal, int CollectBox,
    int Core, int Other, int Total, int RankIndex, string RankName);

internal readonly record struct FameStone(int Id, int Rarity, bool Platinum = false);
internal readonly record struct FameEnchant(int Id, int Rarity, int Upgrade);
internal readonly record struct FameArtifact(int Id, string Color, int Rarity);
internal sealed record FameEquipment(int Id, int Rarity, int MinimumLevel = 0, int Grade = 0, int SetId = 0,
    bool Weapon = false, bool Title = false, int Upgrade = 0, bool Amplified = false, int Forge = 0,
    FameEnchant Enchant = default, IReadOnlyList<FameStone>? Emblems = null);
internal sealed record FameAvatar(int Id, int Slot, int Rarity, int Grade, bool Sky = false,
    IReadOnlyList<FameStone>? Emblems = null);
internal sealed record FamePet(int Id, int Rarity, int Level, FameEnchant Enchant = default,
    IReadOnlyList<FameArtifact>? Artifacts = null);
internal sealed record FameMedal(int Id, int Rarity, int Upgrade, IReadOnlyList<FameStone>? Gems = null);
internal sealed record FameInput
{
    public IReadOnlyList<FameEquipment> Equipment { get; init; } = [];
    public IReadOnlyList<FameAvatar> Avatars { get; init; } = [];
    public bool Sky8Complete { get; init; }
    public FamePet? Pet { get; init; }
    public FameMedal? Medal { get; init; }
    public IReadOnlyList<IReadOnlyList<FameStone>> Boxes { get; init; } = [];
}
