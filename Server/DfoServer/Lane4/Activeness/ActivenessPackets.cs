using System.Buffers.Binary;
using DfoServer.Game.Activeness;

namespace DfoServer.Network;

internal static class ActivityWire
{
    public const ushort Opcode = 0x7f01;
    public static bool TryRead(ReadOnlySpan<byte> data, out ActivityRequest request)
    {
        request = default;
        if (data.Length != 48 || !data[..4].SequenceEqual("APQ2"u8) ||
            BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) != 2 || data[10..12].ContainsAnyExcept((byte)0) ||
            data[36..].ContainsAnyExcept((byte)0)) return false;
        var q = new ActivityRequest(BinaryPrimitives.ReadUInt16LittleEndian(data[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[8..]), BinaryPrimitives.ReadUInt32LittleEndian(data[12..]),
            BinaryPrimitives.ReadInt64LittleEndian(data[16..]), BinaryPrimitives.ReadUInt64LittleEndian(data[24..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[32..]));
        if (q.Nonce == 0 || q.Claim > 3 ||
            (q.Claim == 0 ? q.Character != 0 || q.Day != 0 || q.Fingerprint != 0 || q.Generation != 0 :
            q.Character == 0 || q.Day == 0 || q.Fingerprint <= 0 || q.Generation == 0)) return false;
        request = q;
        return true;
    }

    public static byte[] Encode(ActivityView? view, ushort character, ulong generation, uint nonce, ActivityStatus status)
    {
        var data = new byte[184];
        void U16(int at, ushort n) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), n);
        void U32(int at, uint n) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), n);
        void U64(int at, ulong n) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), n);
        "APS2"u8.CopyTo(data);
        U16(4, 2); U16(6, 184); U16(8, (ushort)status); U16(10, character);
        U64(32, generation); U32(40, nonce);
        if (view == null) return data;
        U16(12, view.Points); U16(14, view.Catalog.Rewards[2].Required);
        data[16] = view.Claimed; U32(20, (uint)view.Day); U64(24, (ulong)view.Catalog.Fingerprint);
        U32(44, view.Replayed ? 1u : 0u);
        for (int i = 0; i < 8; i++)
        {
            int o = 48 + 8 * i;
            var t = view.Catalog.Tasks[i];
            U16(o, t.ID); U16(o+2, t.Target); U16(o+4, t.Points); U16(o+6, view.Progress[i]);
        }
        for (int i = 0; i < 3; i++)
        {
            int o = 112 + 24 * i;
            var r = view.Catalog.Rewards[i];
            U16(o, r.ID); U16(o+2, r.Required); U32(o+4, r.HappyTokens); U32(o+8, r.PotionID);
            U32(o+12, r.PotionCount); U32(o+16, r.InvitationID); U32(o+20, r.InvitationCount);
        }
        return data;
    }
}
