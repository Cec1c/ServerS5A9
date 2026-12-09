using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace DfoServer.Game.Invite;

// 一个进程持有一个活动专用密钥。会话标识由活动生成，不外发原生认证 session id。
internal sealed class InviteToken
{
    readonly byte[] key;
    public InviteToken(byte[] secret)
    {
        if (secret.Length < 32) throw new ArgumentException("邀请签名密钥至少需要 32 字节。", nameof(secret));
        key = (byte[])secret.Clone();
    }
    sealed record Ticket(InviteActor Actor, long Issued);
    public string Sign(InviteActor actor, DateTimeOffset now)
    {
        string body = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Ticket(actor, now.ToUnixTimeSeconds())));
        return body + "." + WebEncoders.Base64UrlEncode(Mac(body));
    }

    byte[] Mac(string encoded) => HMACSHA256.HashData(key, Encoding.ASCII.GetBytes("d95/seria-invite/v1/" + encoded));

    public InviteActor Verify(string? token, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 1024) throw InviteError.Unauthorized();
        int dot = token.IndexOf('.');
        if (dot <= 0 || token.Length - dot != 44) throw InviteError.Unauthorized();
        string body = token[..dot], signature = token[(dot+1)..];
        try
        {
            byte[] bytes = WebEncoders.Base64UrlDecode(signature);
            if (WebEncoders.Base64UrlEncode(bytes) != signature ||
                !CryptographicOperations.FixedTimeEquals(bytes, Mac(body))) throw InviteError.Unauthorized();
            var ticket = JsonSerializer.Deserialize<Ticket>(WebEncoders.Base64UrlDecode(body));
            long seconds = now.ToUnixTimeSeconds();
            if (ticket?.Actor is not { Character: > 0, CredentialRevision: > 0 } actor ||
                actor.Session == Guid.Empty || ticket.Issued > seconds || ticket.Issued <= seconds - 1800)
                throw InviteError.Unauthorized();
            return actor;
        }
        catch (FormatException) { throw InviteError.Unauthorized(); }
        catch (JsonException) { throw InviteError.Unauthorized(); }
    }
}
