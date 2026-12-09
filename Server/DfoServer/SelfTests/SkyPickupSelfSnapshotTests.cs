using System.Buffers.Binary;
using DfoServer.Game.Dungeons;
using DfoServer.Network.Builders.Inventory;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static class SkyPickupSelfSnapshotTests
{
    static readonly SkyPickupEntitlement Complete = new([101, 102, 103, 104, 105, 106, 107, 108], null);
    const long Now = 1_800_000_000;

    static byte[] BlankReply()
    {
        var body = new byte[512];
        "CFR1"u8.CopyTo(body);
        body[4] = 2;
        body[8] = 7;
        body[12] = 9;
        body[16] = 77;
        return body;
    }

    public static void CompareGolden(string path, byte[]? blankReply = null)
    {
        var body = blankReply ?? BlankReply();
        That(SkyPickupSelfSnapshot.TryWrite(body, 77, Complete, Now), "接受本人查询快照");
        Bytes(body, File.ReadAllBytes(path), "共享 C++ 夹具的 512 字节与写入结果完全相同");
        Console.WriteLine("PASS 2 CFR1 v2 shared golden fixture assertions");
    }

    public static void RunCore()
    {
        int start = Count;
        var random = new Random(209);
        var source = new byte[512];
        random.NextBytes(source);
        BlankReply().AsSpan(0, 22).CopyTo(source);
        source[142] = 0xAC;
        source[143] = 0xDA;
        foreach (byte action in new byte[] { 0, 1, 2, 3, 4, 5 })
        {
            var body = (byte[])source.Clone();
            body[6] = action;
            body[7] = 5;
            var expected = (byte[])body.Clone();
            for (int slot = 0; slot < 8; slot++)
                BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(48 + slot * 4), (uint)(101 + slot));
            expected[142] = 0xAD;
            That(SkyPickupSelfSnapshot.TryWrite(body, 77, Complete with { ExpiresAtUnixSeconds = Now + 1 }, Now),
                "当前本人成功回执可写入 " + action);
            Bytes(body, expected, "只修改八个ID和标志位0");
            expected.AsSpan(48, 32).Clear();
            expected[142] = 0xAC;
            That(SkyPickupSelfSnapshot.TryWrite(body, 77, null, Now), "撤销资格覆盖已有状态");
            Bytes(body, expected, "撤销清零八件及位0，其他字节保真");
        }
        foreach (var invalid in new SkyPickupEntitlement[] {
            Complete with { ExpiresAtUnixSeconds = Now }, Complete with { ExpiresAtUnixSeconds = Now - 1 },
            new(default, null), new([1, 2], null), new([1, 2, 3, 4, 5, 6, 7, 0], null),
            new([1, 2, 3, 4, 5, 6, 7, 7], null) })
        {
            var body = (byte[])source.Clone();
            body[142] |= 1;
            var expected = (byte[])source.Clone();
            expected.AsSpan(48, 32).Clear();
            That(SkyPickupSelfSnapshot.TryWrite(body, 77, invalid, Now) && body.SequenceEqual(expected),
                "已到期或不完整资格清除旧数据");
        }
        foreach (var (offset, value) in new (int, byte)[] {
            (0, 0), (4, 1), (5, 1), (6, 6), (6, 7), (6, 255), (7, 6),
            (16, 0), (16, 78), (19, 1), (20, 1), (21, 1) })
        {
            var body = (byte[])source.Clone();
            body[offset] = value;
            var before = (byte[])body.Clone();
            That(!SkyPickupSelfSnapshot.TryWrite(body, 77, Complete, Now) && body.SequenceEqual(before),
                $"非本人成功快照应逐字节保留 ({offset}, {value})");
        }
        foreach (int length in new[] { 0, 20, 511, 513 })
        {
            var body = new byte[length];
            source.AsSpan(0, Math.Min(length, 512)).CopyTo(body);
            var before = (byte[])body.Clone();
            That(!SkyPickupSelfSnapshot.TryWrite(body, 77, Complete, Now) && body.SequenceEqual(before),
                "错误长度不修改");
        }
        Console.WriteLine($"PASS {Count - start} CFR1 本人快照字段保真及拒绝断言");
    }
}
