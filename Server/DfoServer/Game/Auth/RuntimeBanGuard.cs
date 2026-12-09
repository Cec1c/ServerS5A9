using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace DfoServer.Game.Auth;

internal sealed record RuntimeBanEntry(string Target, string Reason, long? ExpiresAtUtc);

internal sealed record RuntimeCidrBan(string Target, uint Network, uint Mask, string Reason, long? ExpiresAtUtc);

internal sealed record RuntimeBanSyncPayload(
    RuntimeBanEntry[]? Accounts,
    RuntimeBanEntry[]? Ips,
    RuntimeBanEntry[]? Cidrs);

internal sealed record RuntimeBanSnapshot(
    IReadOnlyDictionary<string, RuntimeBanEntry> Accounts,
    IReadOnlyDictionary<string, RuntimeBanEntry> Ips,
    IReadOnlyList<RuntimeCidrBan> Cidrs,
    long UpdatedAtUtc);

/// <summary>
/// 运行态账号 / IP / IPv4 CIDR 网段封禁守卫。
/// 读路径完全无锁（volatile 快照原子切换），供 TCP Accept、原生登录与注册入口实时拦截。
/// </summary>
internal sealed class RuntimeBanGuard
{
    readonly object gate = new();
    readonly string? persistPath;
    volatile RuntimeBanSnapshot snapshot = new(
        new Dictionary<string, RuntimeBanEntry>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, RuntimeBanEntry>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<RuntimeCidrBan>(),
        0);

    public RuntimeBanGuard(string? persistPath = null)
    {
        this.persistPath = persistPath;
        if (!string.IsNullOrWhiteSpace(persistPath))
            TryLoadFromDisk(persistPath);
    }

    public RuntimeBanSnapshot Current => snapshot;

    public bool IsIpBlocked(IPAddress? address, out string reason)
    {
        reason = "";
        if (address is null) return false;
        IPAddress normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (IPAddress.IsLoopback(normalized)) return false;

        var current = snapshot;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string text = normalized.ToString();
        if (current.Ips.TryGetValue(text, out var entry) && IsActive(entry.ExpiresAtUtc, now))
        {
            reason = string.IsNullOrWhiteSpace(entry.Reason) ? "IP 已被封禁" : entry.Reason;
            return true;
        }
        if (normalized.AddressFamily == AddressFamily.InterNetwork && current.Cidrs.Count > 0)
        {
            uint ipVal = ToIPv4UInt32(normalized);
            foreach (var cidr in current.Cidrs)
            {
                if (!IsActive(cidr.ExpiresAtUtc, now)) continue;
                if ((ipVal & cidr.Mask) == cidr.Network)
                {
                    reason = string.IsNullOrWhiteSpace(cidr.Reason) ? "网段已被封禁" : cidr.Reason;
                    return true;
                }
            }
        }
        return false;
    }

    public bool IsAccountBlocked(string? accountId, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(accountId)) return false;
        var current = snapshot;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string key = accountId.Trim().ToLowerInvariant();
        if (current.Accounts.TryGetValue(key, out var entry) && IsActive(entry.ExpiresAtUtc, now))
        {
            reason = string.IsNullOrWhiteSpace(entry.Reason) ? "账号已被封禁" : entry.Reason;
            return true;
        }
        return false;
    }

    public RuntimeBanSnapshot Replace(RuntimeBanSyncPayload payload)
    {
        var accounts = new Dictionary<string, RuntimeBanEntry>(StringComparer.OrdinalIgnoreCase);
        if (payload.Accounts is not null)
        {
            foreach (var item in payload.Accounts)
            {
                if (string.IsNullOrWhiteSpace(item.Target)) continue;
                string key = item.Target.Trim().ToLowerInvariant();
                accounts[key] = new RuntimeBanEntry(key, item.Reason ?? "", item.ExpiresAtUtc);
            }
        }
        var ips = new Dictionary<string, RuntimeBanEntry>(StringComparer.OrdinalIgnoreCase);
        if (payload.Ips is not null)
        {
            foreach (var item in payload.Ips)
            {
                if (string.IsNullOrWhiteSpace(item.Target)) continue;
                if (!IPAddress.TryParse(item.Target.Trim(), out var parsed)) continue;
                if (parsed.IsIPv4MappedToIPv6) parsed = parsed.MapToIPv4();
                if (IPAddress.IsLoopback(parsed)) continue;
                string key = parsed.ToString();
                ips[key] = new RuntimeBanEntry(key, item.Reason ?? "", item.ExpiresAtUtc);
            }
        }
        var cidrs = new List<RuntimeCidrBan>();
        if (payload.Cidrs is not null)
        {
            foreach (var item in payload.Cidrs)
            {
                if (TryParseCidr(item.Target, item.Reason ?? "", item.ExpiresAtUtc, out var cidr))
                    cidrs.Add(cidr);
            }
        }
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var next = new RuntimeBanSnapshot(accounts, ips, cidrs, now);
        lock (gate)
        {
            snapshot = next;
            if (!string.IsNullOrWhiteSpace(persistPath))
                SaveToDisk(persistPath, next);
        }
        return next;
    }

    public object Describe()
    {
        var current = snapshot;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return new
        {
            updatedAtUtc = current.UpdatedAtUtc,
            accounts = current.Accounts.Values.Where(e => IsActive(e.ExpiresAtUtc, now)).ToArray(),
            ips = current.Ips.Values.Where(e => IsActive(e.ExpiresAtUtc, now)).ToArray(),
            cidrs = current.Cidrs.Where(e => IsActive(e.ExpiresAtUtc, now))
                .Select(e => new { target = e.Target, reason = e.Reason, expiresAtUtc = e.ExpiresAtUtc }).ToArray()
        };
    }

    static bool IsActive(long? expiresAtUtc, long now) => !expiresAtUtc.HasValue || expiresAtUtc.Value > now;

    static uint ToIPv4UInt32(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[4];
        address.TryWriteBytes(bytes, out _);
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    static bool TryParseCidr(string? target, string reason, long? expiresAtUtc, out RuntimeCidrBan result)
    {
        result = default!;
        if (string.IsNullOrWhiteSpace(target)) return false;
        string trimmed = target.Trim();
        int slash = trimmed.IndexOf('/');
        if (slash > 0)
        {
            string ipPart = trimmed[..slash];
            string prefixPart = trimmed[(slash + 1)..];
            if (!IPAddress.TryParse(ipPart, out var ip) || !int.TryParse(prefixPart, out int prefix)) return false;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily != AddressFamily.InterNetwork || prefix is < 8 or > 32) return false;
            uint mask = prefix == 0 ? 0u : ~((1u << (32 - prefix)) - 1u);
            uint network = ToIPv4UInt32(ip) & mask;
            // 不允许屏蔽 127.0.0.0/8 回环网段
            if ((network & 0xFF000000u) == 0x7F000000u) return false;
            result = new RuntimeCidrBan(trimmed, network, mask, reason, expiresAtUtc);
            return true;
        }
        return false;
    }

    void TryLoadFromDisk(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            string json = File.ReadAllText(path);
            var payload = JsonSerializer.Deserialize<RuntimeBanSyncPayload>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (payload is not null)
                Replace(payload);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // 启动阶段忽略损坏的外部同步文件，等待 GM 再次同步。
        }
    }

    static void SaveToDisk(string path, RuntimeBanSnapshot data)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var payload = new
            {
                accounts = data.Accounts.Values.ToArray(),
                ips = data.Ips.Values.ToArray(),
                cidrs = data.Cidrs.Select(c => new RuntimeBanEntry(c.Target, c.Reason, c.ExpiresAtUtc)).ToArray()
            };
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(payload));
            File.Move(temp, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 写盘失败不影响内存实时拦截。
        }
    }
}
