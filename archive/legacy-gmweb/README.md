# Legacy Embedded GM Web Console (Archived / 已归档停止维护)

本目录存放已从 `DfoServer` 主程序剥离归档的旧版内嵌 GM 管理网页（原 `Server/DfoServer/GmWeb/gm/*` 与路由映射 `GmWebServer.GmUi.cs`）。

- **当前状态**：已从 `Server/DfoServer/DfoServer.csproj` 嵌入资源与运行时 `/gm/*` 路由中完全移除，**不再参与编译，不再维护**。
- **推荐替代方案**：请使用独立维护的 **[Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)** 作为推荐 GM 管理平台与玩家登录器。
- **服务端接口保留**：服务端原有的 `/api/*` 管理 HTTP API（受 `--gm-web-port` 与 `--gm-token` / `S5A9_GM_TOKEN` 保护，默认关闭）继续保留，供 PurpleMagic 等外部管理工具对接。
- **游戏内客户端网页说明**：`Server/DfoServer/GmWeb/client/*`（客户端登录公告页）、`Server/DfoServer/GmWeb/recharge.html`（游戏内虚拟点券模拟页）及 `Resources/Fame/`、`InviteWeb/`、`WoodpeckerWeb/`、`Lane4/Xiaoyue/UI/` 属于游戏客户端内嵌功能页而非旧版 GM 后台，暂保留在服务端中；Docker 部署默认仅绑定本机回环或内网，不直接暴露至公网。
- **许可证说明**：本目录前端资源移植自 `S5A9GmTool`（`Copyright (c) 2026 rewio`，MIT License），详见仓库根目录 [THIRD-PARTY.md](../../THIRD-PARTY.md)。
