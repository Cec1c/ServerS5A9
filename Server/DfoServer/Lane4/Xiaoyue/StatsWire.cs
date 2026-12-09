using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace DfoServer.Xiaoyue;

public readonly record struct StatsRequest(int Version,uint Id,uint Epoch);
public static class StatsWire
{
    public const ushort Opcode = 0x7f10;
    public const int MaxPayload = 65520 - 20;
    static readonly UTF8Encoding Utf8 = new(false,true);
    static readonly string[] Keys = ["today","week","all"];

    public static bool TryRequest(byte kind,ushort opcode,ReadOnlySpan<byte> body,out StatsRequest request)
    {
        request=default;
        if(kind!=1 || opcode!=Opcode || body.Length!=12 || !body[..3].SequenceEqual("PSQ"u8)) return false;
        int version=body[3]-'0';
        uint id=BinaryPrimitives.ReadUInt32LittleEndian(body[4..]), epoch=BinaryPrimitives.ReadUInt32LittleEndian(body[8..]);
        if(version is <1 or >3 || id==0 || epoch==0) return false;
        request=new(version,id,epoch);
        return true;
    }

    public static byte[] Reply(StatsRequest r,ushort status,ReadOnlySpan<byte> payload=default)
    {
        if(payload.Length>MaxPayload) status=5;
        if(status!=0) payload=default;
        byte[] body=new byte[20+payload.Length];
        "PSR1"u8.CopyTo(body);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4),r.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8),r.Epoch);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(12),status);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(16),(uint)payload.Length);
        payload.CopyTo(body.AsSpan(20));
        return body;
    }

    static int Width(int v) => v switch {1=>5,2=>8,3=>13,_=>throw new InvalidDataException("Stats version")};
    static void CheckValues(long[] a,int width)
    {
        if(a.Length!=17 || a.Take(width).Any(n=>n<0) || a.Skip(13).Any(n=>n<0) ||
           a.Skip(13).Sum()!=a[2] || (width==13 && a.Skip(8).Take(5).Sum()!=a[7]))
            throw new InvalidDataException("Inconsistent statistics");
    }

    public static byte[] Success(StatsRequest r,StatsSnapshot snap)
    {
        int width=Width(r.Version);
        using var ms=new MemoryStream();
        using var w=new BinaryWriter(ms,Utf8,true);
        void Text(string value)
        {
            if(value.Contains('\0') || Utf8.GetByteCount(value)>4096) throw new InvalidDataException("Stats text");
            byte[] b=Utf8.GetBytes(value);
            w.Write((ushort)b.Length); w.Write(b);
        }
        void Values(long[] a)
        {
            CheckValues(a,width);
            for(int i=0;i<width;i++) w.Write(a[i]);
            for(int i=13;i<17;i++) w.Write(a[i]);
        }
        w.Write(Encoding.ASCII.GetBytes("PSA"+(r.Version+1)));
        Text(snap.Account); Text(snap.CharacterId.ToString(CultureInfo.InvariantCulture)); Text(snap.Name);
        Text(snap.UpdatedAt.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture));
        if(r.Version>=2) Text(snap.Adventure);
        if(snap.Periods.Length!=3) throw new InvalidDataException("Period count");
        for(int i=0;i<3;i++)
        {
            var p=snap.Periods[i];
            if(p.Key!=Keys[i]) throw new InvalidDataException("Period order");
            if(p.Roles.Length>1024) return Reply(r,5);
            Text(p.Key); Text(p.Label); Text(p.From); Text(p.Through);
            Values(p.Totals); w.Write((ushort)p.Roles.Length);
            foreach(var row in p.Roles)
            {
                Text(row.Id.ToString(CultureInfo.InvariantCulture)); Text(row.Name); w.Write((byte)(row.Deleted?1:0));
                Values(row.Values);
                if(ms.Length>MaxPayload) return Reply(r,5);
            }
        }
        return Reply(r,0,ms.GetBuffer().AsSpan(0,(int)ms.Length));
    }

    public static ushort Status(ReadOnlySpan<byte> body,StatsRequest expected)
    {
        if(body.Length is <20 or >65520 || !body[..4].SequenceEqual("PSR1"u8) ||
           BinaryPrimitives.ReadUInt32LittleEndian(body[4..])!=expected.Id ||
           BinaryPrimitives.ReadUInt32LittleEndian(body[8..])!=expected.Epoch ||
           BinaryPrimitives.ReadUInt16LittleEndian(body[14..])!=0 ||
           BinaryPrimitives.ReadUInt32LittleEndian(body[16..])!=body.Length-20)
            throw new InvalidDataException("Invalid or stale PSR1 envelope");
        ushort status=BinaryPrimitives.ReadUInt16LittleEndian(body[12..]);
        if(status is not (0 or 2 or 4 or 5) || (status!=0 && body.Length!=20)) throw new InvalidDataException("PSR1 status");
        return status;
    }

    public static StatsSnapshot Decode(byte[] body,StatsRequest expected)
    {
        if(Status(body,expected)!=0) throw new InvalidDataException("Stats unavailable");
        int width=Width(expected.Version);
        using var ms=new MemoryStream(body,20,body.Length-20,false);
        using var reader=new BinaryReader(ms,Utf8);
        byte[] Bytes(int n)
        {
            var bytes=reader.ReadBytes(n);
            if(bytes.Length!=n) throw new EndOfStreamException();
            return bytes;
        }
        string Text()
        {
            ushort n=reader.ReadUInt16();
            if(n>4096) throw new InvalidDataException("Text capacity");
            string value=Utf8.GetString(Bytes(n));
            return value.Contains('\0')?throw new InvalidDataException("NUL in text"):value;
        }
        long Id() => long.TryParse(Text(),NumberStyles.None,CultureInfo.InvariantCulture,out long n) && n>0
            ? n : throw new InvalidDataException("Role id");
        long[] Values()
        {
            long[] a=new long[17];
            for(int i=0;i<width;i++) a[i]=reader.ReadInt64();
            for(int i=13;i<17;i++) a[i]=reader.ReadInt64();
            CheckValues(a,width);
            return a;
        }
        try
        {
            if(Encoding.ASCII.GetString(Bytes(4))!="PSA"+(expected.Version+1)) throw new InvalidDataException("Wrong PSA version");
            string account=Text(); long current=Id(); string name=Text();
            var time=DateTime.ParseExact(Text(),"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
            string adventure=expected.Version>=2?Text():"";
            var periods=new StatsPeriod[3];
            for(int i=0;i<3;i++)
            {
                string key=Text(),label=Text(),from=Text(),through=Text();
                if(key!=Keys[i]) throw new InvalidDataException("Period order");
                var totals=Values();
                int count=reader.ReadUInt16();
                if(count>1024) throw new InvalidDataException("Role count");
                var rows=new StatsRole[count];
                for(int j=0;j<count;j++)
                {
                    long id=Id(); string role=Text();
                    int flag=reader.ReadByte();
                    if(flag>1) throw new InvalidDataException("Role flag");
                    rows[j]=new(id,role,flag==1,Values());
                }
                periods[i]=new(key,label,from,through,totals,rows);
            }
            if(ms.Position!=ms.Length) throw new InvalidDataException("Trailing stats data");
            return new(account,current,name,adventure,new DateTimeOffset(time,TimeSpan.FromHours(8)),periods);
        }
        catch(Exception ex) when(ex is EndOfStreamException or DecoderFallbackException or FormatException or OverflowException)
        { throw new InvalidDataException("Invalid statistics payload",ex); }
    }
}
