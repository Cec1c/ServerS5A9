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

internal sealed class BanRevisionConflictException(long revision) : InvalidOperationException("ban_revision_conflict")
{
    public long Revision { get; } = revision;
}

internal sealed record RuntimeBanMutation(string Kind, string Target, string Action, string Reason, long? ExpiresAtUtc, long? ExpectedRevision);
internal sealed record RuntimeBanMutationResult(RuntimeBanSnapshot Snapshot, string Target, bool Changed, bool Active);

internal sealed record RuntimeBanSnapshot(
    IReadOnlyDictionary<string, RuntimeBanEntry> Accounts,
    IReadOnlyDictionary<string, RuntimeBanEntry> Ips,
    IReadOnlyList<RuntimeCidrBan> Cidrs,
    long UpdatedAtUtc,
    long Revision = 0);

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

    public RuntimeBanSnapshot Replace(RuntimeBanSyncPayload payload, long? expectedRevision = null, bool preserveOmitted = false)
    {
        lock (gate)
        {
            CheckRevision(expectedRevision);
            // Legacy sync replaces all categories; preserveOmitted opts into retaining null categories.
            if (preserveOmitted)
                payload = payload with
                {
                    Accounts = payload.Accounts ?? snapshot.Accounts.Values.ToArray(),
                    Ips = payload.Ips ?? snapshot.Ips.Values.ToArray(),
                    Cidrs = payload.Cidrs ?? snapshot.Cidrs.Select(c => new RuntimeBanEntry(c.Target, c.Reason, c.ExpiresAtUtc)).ToArray()
                };
            return Publish(Build(payload));
        }
    }

    void CheckRevision(long? expected)
    {
        if (expected.HasValue && expected.Value != snapshot.Revision)
            throw new BanRevisionConflictException(snapshot.Revision);
    }

    RuntimeBanSnapshot Publish(RuntimeBanSnapshot next)
    {
        next = next with { Revision = checked(snapshot.Revision + 1) };
        snapshot = next;
        if (!string.IsNullOrWhiteSpace(persistPath)) SaveToDisk(persistPath, next);
        return next;
    }

    public RuntimeBanMutationResult Mutate(RuntimeBanMutation change)
    {
        if (change.Action is not ("ban" or "unban") || change.Kind is not ("account" or "ip" or "cidr") ||
            string.IsNullOrWhiteSpace(change.Target) || change.Target.Length > 160 || change.Target.Any(char.IsControl))
            throw new ArgumentException("封禁目标或操作无效");
        string key = change.Target.Trim().ToLowerInvariant();
        RuntimeCidrBan? cidr = null;
        if (change.Kind == "ip")
        {
            if (!IPAddress.TryParse(key, out var ip)) throw new ArgumentException("IP 无效");
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (IPAddress.IsLoopback(ip)) throw new ArgumentException("不能封禁回环地址");
            key = ip.ToString();
        }
        if (change.Kind == "cidr")
        {
            if (!TryParseCidr(key, change.Reason, change.ExpiresAtUtc, out cidr)) throw new ArgumentException("CIDR 无效");
            key = cidr.Target;
        }
        lock (gate)
        {
            CheckRevision(change.ExpectedRevision);
            var before = snapshot;
            var accounts = new Dictionary<string, RuntimeBanEntry>(before.Accounts, StringComparer.OrdinalIgnoreCase);
            var ips = new Dictionary<string, RuntimeBanEntry>(before.Ips, StringComparer.OrdinalIgnoreCase);
            var cidrs = before.Cidrs.ToList();
            bool ban = change.Action == "ban";
            if (cidr is not null)
            {
                cidrs.RemoveAll(c => c.Network == cidr.Network && c.Mask == cidr.Mask);
                if (ban) cidrs.Add(cidr);
                cidrs = cidrs.OrderBy(c => c.Network).ThenBy(c => c.Mask).ToList();
            }
            else
            {
                var entries = change.Kind == "account" ? accounts : ips;
                if (ban) entries[key] = new(key, change.Reason, change.ExpiresAtUtc);
                else entries.Remove(key);
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool changed = !before.Accounts.OrderBy(p => p.Key).SequenceEqual(accounts.OrderBy(p => p.Key)) ||
                !before.Ips.OrderBy(p => p.Key).SequenceEqual(ips.OrderBy(p => p.Key)) || !before.Cidrs.SequenceEqual(cidrs);
            var next = Publish(new(accounts, ips, cidrs, now));
            return new(next, key, changed, ban && IsActive(change.ExpiresAtUtc, now));
        }
    }

    static RuntimeBanSnapshot Build(RuntimeBanSyncPayload payload)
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
        return new(accounts, ips, cidrs.OrderBy(c => c.Network).ThenBy(c => c.Mask).ToArray(), now);
    }

    public object Describe()
    {
        var current = snapshot;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return new
        {
            revision = current.Revision,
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
            string canonical = $"{network >> 24}.{(network >> 16) & 255}.{(network >> 8) & 255}.{network & 255}/{prefix}";
            result = new RuntimeCidrBan(canonical, network, mask, reason, expiresAtUtc);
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
            {
                using var document = JsonDocument.Parse(json);
                var loaded = Build(payload);
                long revision = document.RootElement.TryGetProperty("revision", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long saved)
                    ? Math.Max(0, saved) : loaded.Accounts.Count + loaded.Ips.Count + loaded.Cidrs.Count > 0 ? 1 : 0;
                snapshot = loaded with { Revision = revision };
            }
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
                revision = data.Revision,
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
