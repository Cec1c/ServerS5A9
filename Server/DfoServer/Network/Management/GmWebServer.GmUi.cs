using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace DfoServer.Network.Management;

internal static partial class GmWebServer
{
    // 只读首版的 GM 页面白名单：全部来自 GmWeb/gm 的内嵌资源，不从磁盘读文件，也不接受相对路径。
    static readonly Dictionary<string, string> GmPageContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["index.html"] = "text/html; charset=utf-8",
        ["app.js"] = "text/javascript; charset=utf-8",
        ["gm-api-adapter.js"] = "text/javascript; charset=utf-8",
        ["request-state.js"] = "text/javascript; charset=utf-8",
        ["styles.css"] = "text/css; charset=utf-8",
        ["workbench.css"] = "text/css; charset=utf-8",
        ["polish.css"] = "text/css; charset=utf-8",
        ["theme.css"] = "text/css; charset=utf-8"
    };

    // /gm/ 是页面根路径；子资源与页面同源，写接口仍由请求边界校验 X-GM-Request: 1。
    // 只用一条 catch-all 路由，避免与显式 /gm/ 路由同时命中造成歧义。
    static void MapGmUi(WebApplication app)
    {
        app.MapGet("/gm/{**path}", (string? path) => GmPage(path));
    }

    static IResult GmPage(string? path)
    {
        string file = string.IsNullOrEmpty(path) ? "index.html" : path;
        if (file.Contains('/') || file.Contains('\\') || file.Contains("..", StringComparison.Ordinal) ||
            !GmPageContentTypes.TryGetValue(file, out string? contentType))
            return Results.NotFound();
        return Results.Text(Assets.Text("gm." + file), contentType);
    }
}
