using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DfoServer.Game.Inventory.Services;

namespace DfoServer.Network.Handlers.Inventory;

internal static class GrowthWire
{
    public static bool TryConfirm(ReadOnlySpan<byte> body, GrowthPreview preview, out short slot)
    {
        slot = -1;
        if (body.Length != 32 || !body[..4].SequenceEqual("GTQ1"u8) ||
            BinaryPrimitives.ReadUInt16LittleEndian(body[4..]) != 1 ||
            BinaryPrimitives.ReadUInt16LittleEndian(body[6..]) != 1 || body[10..16].ContainsAnyExcept((byte)0) ||
            !CryptographicOperations.FixedTimeEquals(body[16..], preview.Nonce.AsSpan())) return false;
        slot = BinaryPrimitives.ReadInt16LittleEndian(body[8..]);
        return true;
    }

    public static byte[] Response(ushort status, ushort characterId, GrowthPreview? view = null)
    {
        byte[] body = new byte[48 + 56 * 96];
        "GTS1"u8.CopyTo(body);
        void U16(int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(offset), value);
        void Id(int offset, int id) => BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(offset), id);
        U16(4, 1); U16(6, status); U16(8, characterId);
        if (view is null) return body;
        U16(10, checked((ushort)view.Targets.Length));
        view.Nonce.AsSpan().CopyTo(body.AsSpan(16));
        Id(32, view.Ticket.Core.ItemId); U16(36, (ushort)view.Ticket.Position.Index);
        body[38] = view.Ticket.Core.Upgrade;
        body[39] = view.Ticket.Core.AmplifyType;
        int offset = 48;
        foreach (var target in view.Targets)
        {
            U16(offset, (ushort)target.Item.Position.Index);
            body[offset + 2] = target.Item.Core.Upgrade;
            Id(offset + 4, target.Item.Core.ItemId);
            int chars = Math.Min(43, target.Name.Length);
            if (chars > 0 && char.IsHighSurrogate(target.Name[chars - 1])) chars--;
            Encoding.Unicode.GetBytes(target.Name.AsSpan(0, chars), body.AsSpan(offset + 8, 86));
            offset += 96;
        }
        return body;
    }
}
