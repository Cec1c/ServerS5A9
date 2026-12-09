namespace DfoServer.Game.Characters;

// Shared by owner-lock and mail-transaction boundaries; management maps this code to HTTP 409.
internal static class ExpectedCharacter
{
    public const string Mismatch = "character_identity_mismatch";

    public static void Require(long? expected, long? actual)
    {
        if (expected.HasValue && expected != actual) throw new InvalidDataException(Mismatch);
    }
}
