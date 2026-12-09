namespace DfoServer.GameWorld.Items;

internal static class GrowthTicketDefinition
{
    public const int Unified = 990033101;
    public static bool Known(int id) => id is >= Unified and <= 990033105;
    public static bool Account(string attachType) => attachType.Trim().Trim('`').Trim() == "[account]";

    public static void Validate(int id, bool equipment, string? path, string attachType)
    {
        if (Known(id) && (!equipment || path is null ||
            !path.StartsWith("private_seria_growth/", StringComparison.OrdinalIgnoreCase) || !Account(attachType)))
            throw new InvalidDataException("成长券资源路径、装备身份或账号绑定不符");
    }
}
