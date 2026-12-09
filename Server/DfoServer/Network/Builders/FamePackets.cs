using System.Buffers.Binary;
using System.Text;
using DfoServer.Game.Characters;
using DfoServer.Game.Fame;

namespace DfoServer.Network.Builders;

internal static class FamePackets
{
    public const ushort SnapshotOpcode = 0x7f30, WebOpcode = 0x7f05;
    public static bool TryQuery(ReadOnlySpan<byte> q, out ushort target)
    {
        target = 0;
        if (q.Length != 24 || !q[..4].SequenceEqual("CFQ1"u8) || BinaryPrimitives.ReadUInt16LittleEndian(q[4..]) != 2 ||
            q[6] != 6 || q[7] != 0 || q[18..].IndexOfAnyExcept((byte)0) >= 0) return false;
        target = BinaryPrimitives.ReadUInt16LittleEndian(q[16..]);
        return target != 0;
    }

    public static ushort[] Categories(FameSnapshot s) =>
        new[]{s.Equipment,s.Craft,s.Enchant,s.Emblem,s.Avatar,s.Pet,s.Medal,s.CollectBox}
            .Select(v => (ushort)Math.Clamp(v,0,ushort.MaxValue)).ToArray();

    public static byte[] Snapshot(ReadOnlySpan<byte> query, Character c)
    {
        byte[] b = new byte[512];
        "CFR1"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4),2);
        query[6..16].CopyTo(b.AsSpan(6));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16),c.Id);
        Inventory.QuickSwapPackets.WriteActor(b,c,null);
        return b;
    }

    public static void WriteScore(byte[] b, FameSnapshot score, string profession)
    {
        Encoding.Unicode.GetBytes(profession.AsSpan(0, Math.Min(profession.Length,31)), b.AsSpan(416,64));
        "FAM1"u8.CopyTo(b.AsSpan(480));
        Put32(484,score.Total); Put16(488,score.RankIndex); Put16(490,1); Put32(508,score.Core);
        Put32(80,score.Total); Put32(84,score.Core); Put32(88,score.Other);
        ushort[] categories = Categories(score);
        for (int i=0; i<categories.Length; i++)
        {
            Put16(492+2*i,categories[i]);
            if (i<6) Put16(92+2*i,categories[i]);
        }
        void Put16(int offset,int value) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset),checked((ushort)value));
        void Put32(int offset,int value) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(offset),checked((uint)value));
    }

    public static byte[] Web(string url)
    {
        byte[] text = Encoding.UTF8.GetBytes(url);
        if (text.Length is 0 or > 480) throw new InvalidDataException("名望榜网址长度超限");
        byte[] reply = new byte[6+text.Length];
        "INVR"u8.CopyTo(reply);
        BinaryPrimitives.WriteUInt16LittleEndian(reply.AsSpan(4), (ushort)text.Length);
        text.CopyTo(reply,6);
        return reply;
    }
}
