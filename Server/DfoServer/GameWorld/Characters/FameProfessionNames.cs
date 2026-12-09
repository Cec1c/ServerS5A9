namespace DfoServer.GameWorld.Characters;

internal sealed class FameProfessionNames(CharacterCatalog characters)
{
    public string Get(byte job, byte grow)
    {
        var options = characters.Get(job).GrowthOptions;
        var branch = options.GrowTypes.FirstOrDefault(x => x.Value == (grow & 15));
        int stage = grow >> 4;
        if (branch != null && stage > 0 && stage <= branch.Awakenings.Count &&
            !string.IsNullOrWhiteSpace(branch.Awakenings[stage-1])) return branch.Awakenings[stage-1];
        return branch?.Label ?? (options.BaseName.Length == 0 ? "冒险家" : options.BaseName);
    }
}
