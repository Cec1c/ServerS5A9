using DfoServer.Development;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace DfoServer.Network.Management;

internal static partial class GmWebServer
{
    static void MapAdmin(WebApplication app, IGmWebData data)
    {
        app.MapGet("/api/admin/v1/meta", () => Results.Json(data.AdminMeta()));
        app.MapGet("/api/admin/v1/dashboard", () => Results.Json(data.AdminDashboard()));
        app.MapGet("/api/admin/v1/quests", (string? q, string? category, int? page, int? pageSize) =>
            InvalidAdminPage(q, null, page, pageSize) is { } error ? Bad(error) :
                category is { Length: > 0 } && category != "*" && !DevelopmentGm.QuestCategories.Any(row => row.Key == category) ? Bad("任务分类无效") :
                Results.Json(data.AdminQuests(q, category, page ?? 1, pageSize ?? 50)));
        app.MapGet("/api/admin/v1/accounts", (string? q, bool? disabled, int? page, int? pageSize) =>
            InvalidAdminPage(q, null, page, pageSize) is { } error ? Bad(error) :
                Results.Json(data.AdminAccounts(q, disabled, page ?? 1, pageSize ?? 20)));
        app.MapGet("/api/admin/v1/characters", (string? q, string? accountId, int? page, int? pageSize) =>
            InvalidAdminPage(q, accountId, page, pageSize) is { } error ? Bad(error) :
                Results.Json(data.AdminCharacters(q, accountId, page ?? 1, pageSize ?? 20)));
    }

    static string? InvalidAdminPage(string? query, string? accountId, int? page, int? pageSize) =>
        page is < 1 || pageSize is < 1 or > 100 ? "page 必须 >= 1，pageSize 必须为 1..100" :
        query is not null && (query.Length > 160 || query.Any(char.IsControl)) ||
        accountId is not null && (accountId.Length > 160 || accountId.Any(char.IsControl)) ? "搜索条件无效" : null;
}
