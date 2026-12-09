using System.Security.Cryptography;
using System.Text;
using System.Buffers.Text;

namespace DfoServer.Game.Woodpecker;

// 仅保存随机凭据的摘要，票据的身份来源是服务进程内当前游戏会话。
internal sealed class WoodpeckerTickets(TimeProvider clock)
{
    sealed record Entry(string Type, WoodpeckerPlayer? Player, DateTimeOffset Until);
    readonly byte[] secret=RandomNumberGenerator.GetBytes(32);
    readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
    readonly object gate=new();
    DateTimeOffset nextSweep;
    static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
    byte[] Mac(string nonce) => HMACSHA256.HashData(secret,Encoding.ASCII.GetBytes("d95/woodpecker/menu/v1/"+nonce));

    public string Menu(WoodpeckerPlayer actor)
    {
        string nonce=New("menu",actor,TimeSpan.FromSeconds(60));
        return nonce+"."+Base64Url.EncodeToString(Mac(nonce));
    }

    public WoodpeckerPlayer Exchange(string token)
    {
        if (token.Length!=87 || token[43]!='.') throw WoodpeckerError.Login();
        string nonce=token[..43];
        // 比较规范的 Base64URL 字符串，同时拒绝非规范编码。
        byte[] expected=Encoding.ASCII.GetBytes(Base64Url.EncodeToString(Mac(nonce)));
        if (!CryptographicOperations.FixedTimeEquals(expected,Encoding.ASCII.GetBytes(token[44..])))
            throw WoodpeckerError.Login();
        return Get(nonce,"menu",true).Player!;
    }

    public string New(string role,WoodpeckerPlayer? actor,TimeSpan ttl)
    {
        string token=Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        lock (gate)
        {
            var now=clock.GetUtcNow();
            if (now>=nextSweep)
            {
                foreach(var key in entries.Where(kv=>kv.Value.Until<=now).Select(kv=>kv.Key).ToArray()) entries.Remove(key);
                nextSweep=now.AddSeconds(15);
            }
            if(entries.Count>=8192) throw new WoodpeckerError(503,"会话已满，请稍后重试");
            entries.Add(Digest(token),new(role,actor,now+ttl));
        }
        return token;
    }

    public WoodpeckerPlayer? Session(string? token,string role) => Get(token,role,false).Player;
    public void Logout(string? token,string role) => Get(token,role,true);
    Entry Get(string? token,string role,bool consume)
    {
        if(token?.Length!=43) throw WoodpeckerError.Login();
        string key=Digest(token);
        lock(gate)
        {
            if(!entries.TryGetValue(key,out var entry) || entry.Type!=role) throw WoodpeckerError.Login();
            if(consume || entry.Until<=clock.GetUtcNow()) entries.Remove(key);
            if(entry.Until<=clock.GetUtcNow()) throw WoodpeckerError.Login();
            return entry;
        }
    }
}
