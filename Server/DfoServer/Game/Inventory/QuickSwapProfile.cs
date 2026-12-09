using System.Buffers.Binary;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;

namespace DfoServer.Game.Inventory;

internal readonly record struct QuickSwapRequest(byte Action, byte Profile, uint Sequence, uint Epoch, uint Argument)
{
    public const ushort Opcode = 0x7f30;
    public static QuickSwapRequest? Parse(ReadOnlySpan<byte> body)
    {
        if (body.Length != 24 || !body[..4].SequenceEqual("CFQ1"u8) ||
            BinaryPrimitives.ReadUInt16LittleEndian(body[4..]) != 2 || body[6] > 5 ||
            body[7] >= 6 || BinaryPrimitives.ReadUInt32LittleEndian(body[20..]) != 0)
            return null;
        uint arg = BinaryPrimitives.ReadUInt32LittleEndian(body[16..]);
        bool valid = body[6] switch
        {
            2 => arg < 29,
            5 => (arg & ~0x700ffu) == 0,
            _ => arg == 0
        };
        return valid ? new(body[6], body[7], BinaryPrimitives.ReadUInt32LittleEndian(body[8..]),
            BinaryPrimitives.ReadUInt32LittleEndian(body[12..]), arg) : null;
    }
}

internal sealed record QuickSwapItem(short Part, int ItemId, string Fingerprint);
internal sealed record QuickSwapProfile(uint Key, QuickSwapItem[] Items)
{
    internal static ReadOnlySpan<short> Parts => [0,1,2,3,4,5,6,7,8,9,10,12,13,14,15,16,17,18,19,20,21,22,23,25,26,27,28,29,32];
    public static QuickSwapProfile Empty { get; } = new(0, []);
}

internal interface IQuickSwapStore
{
    QuickSwapProfile[] QuickSwap(AccountOwners.Lease owner, Character selected, QuickSwapRequest request, QuickSwapItem[]? captured);
}
