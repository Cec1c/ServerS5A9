using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace DfoServer.Game.Ranking;

internal readonly record struct RankRequest(uint Id, uint Epoch, byte Metric, byte Period, byte Mode, int Offset, bool Named);

// 0x7F12 私有协议。调用方只传当前已认证会话的账号。
internal static class AccountRanking
{
    internal const ushort Opcode = 0x7F12;

    internal static bool TryParse(ReadOnlySpan<byte> body, out RankRequest request)
    {
        request = default;
        if (body.Length != 20) return false;
        bool named = body[..4].SequenceEqual("RKQ2"u8);
        if (!named && !body[..4].SequenceEqual("RKQ1"u8)) return false;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
        uint epoch = BinaryPrimitives.ReadUInt32LittleEndian(body[8..]);
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(body[16..]);
        if (id == 0 || epoch == 0 || body[12] > 4 || body[13] > 2 || body[14] > 1 || body[15] != 0 ||
            offset > 100000 || offset % 5 != 0) return false;
        request = new(id, epoch, body[12], body[13], body[14], (int)offset, named);
        return true;
    }

    internal static (string From, string Through) Window(byte period, DateTimeOffset now)
    {
        if (period == 2) return ("", "");
        var day = now.ToOffset(TimeSpan.FromHours(8)).AddHours(-6).Date;
        var start = period == 1 ? day.AddDays(-(((int)day.DayOfWeek + 6) % 7)) : day;
        var end = period == 1 ? start.AddDays(6) : start;
        return (start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    internal static byte[] Failure(RankRequest request, ushort status)
    {
        if (status is not (2 or 4 or 5)) throw new ArgumentOutOfRangeException(nameof(status));
        return Envelope(request, status, 0);
    }

    internal static byte[] Envelope(RankRequest request, ushort status, int length)
    {
        var result = new byte[20 + length];
        "RKR1"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), request.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), request.Epoch);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(12), status);
        Put32(result, 16, length);
        return result;
    }

    internal static void Put32(Span<byte> buffer, int offset, long n) =>
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], checked((uint)n));

    internal static void WriteRankName(Span<byte> buffer, string value, string fallback)
    {
        int used = 0;
        Span<char> chars = stackalloc char[2];
        foreach (var r in value.EnumerateRunes())
        {
            if (Rune.IsControl(r) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format || r.Value is '<' or '>') continue;
            if (used + 2 * r.Utf16SequenceLength > 62) break;
            int count = r.EncodeToUtf16(chars);
            used += Encoding.Unicode.GetBytes(chars[..count], buffer[used..]);
        }
        if (used == 0) Encoding.Unicode.GetBytes(fallback, buffer);
    }

}
