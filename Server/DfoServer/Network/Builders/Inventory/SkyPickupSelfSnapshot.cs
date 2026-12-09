using System.Buffers.Binary;
using DfoServer.Game.Dungeons;

namespace DfoServer.Network.Builders.Inventory;

internal static class SkyPickupSelfSnapshot
{
    // false 表示原样保留整个回包。调用方负责 owner、选角 epoch 和实际发布时的门禁。
    public static bool TryWrite(Span<byte> body, ushort characterId, SkyPickupEntitlement? entitlement, long nowUnixSeconds)
    {
        if (body.Length != 512 || !body[..4].SequenceEqual("CFR1"u8) ||
            BinaryPrimitives.ReadUInt16LittleEndian(body[4..]) != 2 ||
            body[6] > 5 || body[7] >= 6 ||
            characterId == 0 || BinaryPrimitives.ReadUInt32LittleEndian(body[16..]) != characterId)
            return false;
        ushort status = BinaryPrimitives.ReadUInt16LittleEndian(body[20..]);
        if (status != 0 && !(body[6] == 1 && status == 2) && !(body[6] == 2 && status <= 4))
            return false;

        ReadOnlySpan<int> ids = entitlement is null ? [] : entitlement.TemplateIds.AsSpan();
        long? expires = entitlement?.ExpiresAtUnixSeconds;
        bool complete = ids.Length == 8 && (expires is null || nowUnixSeconds < expires.Value);
        for (int slot = 0; complete && slot < ids.Length; slot++)
            complete = ids[slot] > 0 && !ids[..slot].Contains(ids[slot]);

        Span<byte> parts = body.Slice(48, 32);
        if (complete)
        {
            for (int slot = 0; slot < 8; slot++)
                BinaryPrimitives.WriteUInt32LittleEndian(parts[(4 * slot)..], (uint)ids[slot]);
            body[142] |= 1;
        }
        else
        {
            parts.Clear();
            body[142] &= 0xFE;
        }
        return true;
    }
}
