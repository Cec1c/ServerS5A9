using DfoServer.Game.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace DfoServer.Network.Management;

internal static partial class GmWebServer
{
    internal sealed record SecurityBanSyncBody(
        RuntimeBanEntry[]? Accounts,
        RuntimeBanEntry[]? Ips,
        RuntimeBanEntry[]? Cidrs,
        bool? Confirm,
        long? ExpectedRevision = null, bool? PreserveOmitted = null);

    internal sealed record BanMutateBody(string Kind, string Target, string Action, bool? Confirm, string? Reason = null,
        string? ExpiresAtUtc = null, long? ExpectedRevision = null);

    static IResult BanWrite(Func<object> execute)
    {
        try { return Results.Json(new { ok = true, data = execute() }); }
        catch (BanRevisionConflictException conflict)
        {
            return Results.Json(new { ok = false, code = "ban_revision_conflict", error = "封禁版本已变化，请重新读取", currentRevision = conflict.Revision }, statusCode: 409);
        }
        catch (ArgumentException error) { return Bad(error.Message); }
    }

    internal sealed record BroadcastBody(
        string? Style,
        string? Message,
        string? Sender,
        string? Title,
        string? Target,
        bool? Confirm);

    internal sealed record ContractWriteBody(
        string Account,
        string? Name,
        int Type,
        int Days,
        string? Mode,
        bool? Confirm);

    internal sealed record DungeonQuotaResetBody(
        string Account,
        string? Name,
        string? QuotaKey,
        bool? Confirm);

    static void MapSecurityAndExtensions(WebApplication app, IGmWebData data)
    {
        // 1. 运行态封禁同步与查询（账号 / IP / CIDR 网段，同步时自动踢掉在线封禁账号）
        app.MapGet("/api/security/bans", () => Results.Json(new { ok = true, data = data.ReadSecurityBans() }));
        app.MapPost("/api/security/bans/sync", (HttpContext http, SecurityBanSyncBody body) =>
        {
            if (body.Confirm != true) return Bad("需要二次确认");
            if (body.ExpectedRevision is < 0) return Bad("expectedRevision 必须为非负整数");
            return BanWrite(() =>
            {
                var result = data.SyncSecurityBans(new(body.Accounts, body.Ips, body.Cidrs), body.ExpectedRevision, body.PreserveOmitted == true);
                data.Audit.Append(new(DateTimeOffset.Now, Operator(http), "security-bans-sync", "-", "sync", true, "", "", "OK"));
                return result;
            });
        });
        app.MapPost("/api/admin/v1/security/bans/mutate", (HttpContext http, BanMutateBody body) =>
        {
            if (body.Confirm != true) return Bad("需要二次确认");
            long? expires = null;
            if (body.ExpiresAtUtc is not null)
            {
                if (!EventTime.IsMatch(body.ExpiresAtUtc) || !DateTimeOffset.TryParse(body.ExpiresAtUtc,
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var time))
                    return Bad("expiresAtUtc 须为带时区的 ISO8601 时间");
                expires = time.ToUnixTimeSeconds();
            }
            if (body.ExpectedRevision is < 0 || body.Reason is { Length: > 1000 } || body.Reason?.Any(char.IsControl) == true)
                return Bad("封禁参数无效");
            return BanWrite(() =>
            {
                var result = data.MutateSecurityBan(new(body.Kind, body.Target, body.Action, body.Reason ?? "", expires, body.ExpectedRevision));
                data.Audit.Append(new(DateTimeOffset.Now, Operator(http), "ban-" + body.Action, body.Target, body.Kind, true, "", "", "OK"));
                return result;
            });
        });

        // 2. 登录历史与副本通关流水（支撑仪表盘活跃、反作弊通关统计、异常雷达、作弊特征审查）
        app.MapGet("/api/login-history", (string? account, int? limit) =>
        {
            if (account is not null && !Token.IsMatch(account)) return Bad("账号参数无效");
            return Results.Json(new { ok = true, data = data.ReadLoginHistory(account, limit ?? 100) });
        });
        app.MapGet("/api/dungeon-clears", (string? account, int? characterId, long? from, long? to, int? limit) =>
        {
            if (account is not null && !Token.IsMatch(account)) return Bad("账号参数无效");
            return Results.Json(new { ok = true, data = data.ReadDungeonClears(account, characterId, from, to, limit ?? 200) });
        });

        // 3. 扩展游戏内广播（弹窗 / 聊天系统消息 / 官方 GM 喇叭 / 定向角色）
        app.MapPost("/api/broadcast", (HttpContext http, BroadcastBody body) =>
        {
            if (body.Confirm != true) return Bad("需要二次确认");
            string message = (body.Message ?? "").Trim();
            if (string.IsNullOrEmpty(message) || message.Any(char.IsControl))
                return Bad("广播内容不能为空或包含控制字符");
            if (System.Text.Encoding.UTF8.GetByteCount(message) > 600)
                return Bad("广播内容不能超过 600 字节（UTF-8）");
            string style = string.IsNullOrWhiteSpace(body.Style) ? "both" : body.Style.Trim().ToLowerInvariant();
            if (style is not ("both" or "system" or "megaphone" or "popup"))
                return Bad("广播样式须为 both、system、megaphone 或 popup");
            string sender = string.IsNullOrWhiteSpace(body.Sender) ? "GM公告" : body.Sender.Trim();
            string title = string.IsNullOrWhiteSpace(body.Title) ? "系统公告" : body.Title.Trim();
            string? target = string.IsNullOrWhiteSpace(body.Target) ? null : body.Target.Trim();
            var result = data.Broadcast(style, message, sender, title, target);
            data.Audit.Append(new(DateTimeOffset.Now, Operator(http), "broadcast-" + style, target ?? "all", message, true, "", "", "OK"));
            return Results.Json(new { ok = true, data = result });
        });

        // 4. 完整账号契约读写（黑钻56 / 达人27[双源同步] / 霸王22 / 黄金牌58 / 成长84 / 晶体97 / 拍卖券29 / 网吧128）
        app.MapGet("/api/accounts/{account}/contracts", (string account) =>
            !Token.IsMatch(account) ? Bad("账号无效") : Results.Json(new { ok = true, data = data.ReadAccountContracts(account) }));
        app.MapPost("/api/contracts", (HttpContext http, ContractWriteBody body) =>
        {
            if (body.Confirm != true || !Token.IsMatch(body.Account ?? "")) return Bad("需要有效账号与二次确认");
            if (body.Days is < 0 or > 3650) return Bad("契约天数须在 0–3650");
            if (body.Type is not (56 or 27 or 22 or 58 or 84 or 97 or 29 or 128))
                return Bad("不支持的契约编号");
            string mode = string.IsNullOrWhiteSpace(body.Mode) ? "extend" : body.Mode.Trim().ToLowerInvariant();
            if (mode is not ("extend" or "set")) return Bad("模式须为 extend 或 set");
            string account = body.Account!;
            try
            {
                var result = data.WriteAccountContract(account, body.Name, body.Type, body.Days, mode);
                data.Audit.Append(new(DateTimeOffset.Now, Operator(http), $"contract-{body.Type}", account, $"{mode}:{body.Days}d", true, "", "", "OK"));
                return Results.Json(new { ok = true, data = result });
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or ArgumentException)
            {
                data.Audit.Append(new(DateTimeOffset.Now, Operator(http), $"contract-{body.Type}", account, $"{mode}:{body.Days}d", false, "", "", ex.Message));
                return Bad(ex.Message);
            }
        });

        // 5. 角色副本额度只读明细与单项重置
        app.MapGet("/api/characters/{account}/{name}/dungeon-quotas", (string account, string name) =>
        {
            if (!Token.IsMatch(account) || !Token.IsMatch(name)) return Bad("账号或角色名无效");
            var result = data.ReadCharacterDungeonQuotas(account, name);
            return result is null ? Results.Json(new { ok = false, error = "角色不存在" }, statusCode: 404)
                : Results.Json(new { ok = true, data = result });
        });
        app.MapPost("/api/dungeon-quotas/reset", (HttpContext http, DungeonQuotaResetBody body) =>
        {
            if (body.Confirm != true || !Token.IsMatch(body.Account ?? "")) return Bad("需要有效账号与二次确认");
            string account = body.Account!;
            string key = (body.QuotaKey ?? "weekly_entry").Trim().ToLowerInvariant();
            string cmd = key switch
            {
                "fatigue_battery" => $"account {account} fatigue-battery-fill",
                "dungeon_limit" or "crack_daily" => $"account {account} dungeon-limit-reset",
                "reward_limit" => $"account {account} reward-limit-reset",
                _ when key.StartsWith("weekly_entry", StringComparison.Ordinal) => $"account {account} weekly-entry-reset",
                _ => $"account {account} weekly-entry-reset"
            };
            return Run(http, data, "dungeon-quota-reset:" + key, account, body.Name ?? "*", cmd, null);
        });
    }
}
