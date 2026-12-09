# 版本来源与整理范围

整理日期：2026-12-09（北京时间）。

## 基线与演进

本仓库以 `2026-12-03` 导出的协作基线（`20261202-fiendwar-world-entry-display`）为起点，并在 `2026-12-08` 至 `2026-12-09` 期间合入了以下工程演进后初始化为公开仓库 `Cec1c/ServerS5A9`：

1. **Docker + MariaDB 10.11+ 默认主线**：新增多阶段 `Dockerfile`、`docker-compose.yml`、`.env.example`、`docker/entrypoint.sh` 与 `docs/DOCKER_DEPLOYMENT.md`，默认以基于 `MySqlConnector 3.0.0` 与 InnoDB 行级锁并发的 MariaDB 10.11+（`SaveVersion = 225`、`292` 张表）作为主存储后端，并提供 `Tools/DbMigrate/` 供历史 SQLite 存档一次性无损迁入 MariaDB；旧版 SQLite 降级为历史边缘留档，不再维护。
2. **Rust 零 GC 组队 UDP 中转边车**：新增 `Tools/PartyRelaySidecar/`（`dnf95-party-relay`，Rust 2021 + Tokio + socket2），支持通过 Docker `--profile sidecar` 或 `--party-relay-mode Sidecar` 经 Unix Domain Socket 与主进程协作。
3. **旧版内嵌 GM 网页剥离归档与生态分工**：将原 `Server/DfoServer/GmWeb/gm/*` 与 `GmWebServer.GmUi.cs` 剥离并归档至 `archive/legacy-gmweb/`（不再编译、不再维护），保留 `/api/*` 管理 HTTP API 供推荐配套工具 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic) 对接；保留 `Server/DfoServer/GmWeb/client/*`、`recharge.html` 及名望/活跃度/小悦/拉新/啄木鸟等游戏内嵌客户端页面。

> 历史参考：早期 `2026-12-03` SQLite 单后端导出快照对应的原部署版 `DfoServer.dll` SHA256 为 `0dadab6ce677339c3b56c9afc494d7fad9f1536b569cc7cb1af8f0c55f78de4e`；本仓库在此基础上新增了上述 2026-12-08–09 演进，编译路径、SDK 与新模块均会改变程序集产物。

## 公开初始化前的脱敏与卫生整理

1. **历史迁移诊断脱敏**（继承自 `2026-12-03` 整理）：`Server/DfoServer/SelfTests/LegacyCapsuleIntegrationTests.cs` 中的六个历史测试账号统一替换为 `collab_fixture_01`–`collab_fixture_06` 合成标识。
2. **测试网段脱敏**：将 `PartyRelayService.cs`、`PartyRelayTests.cs` 与 `Tools/PartyRelaySidecar/src/relay.rs` 中的运营商 CGNAT 示例地址统一替换为 RFC 5737 文档测试网段（`198.51.100.96`、`198.51.100.160`、`203.0.113.229`），保持同 `/16` 匹配与跨网段拒绝语义完全一致。
3. **本机绝对路径清理**：将 `Tools/DbMigrate/generate_mariadb_schema.py` 的硬编码根目录改为相对仓库根自动推导并支持 `--root`；移除 5 处协议抓包注释中的 Windows 盘符前缀。
4. **跨端标识与过时引用清理**：修正 `Server/DfoServer/Resources/Fame/leaderboard.html` 页头徽标为 `DNF95`；清理 `ServerCommand.cs` 中指向仓外文件的失效路径提示。
5. **兼容性保留说明**：
   - `Server/DfoServer/Network/Management/FameHttpEndpoints.cs` 中的 HMAC 域分隔前缀保留既有字符串以兼容已签发的短期名望令牌（仅在显式配置 `DFO_FAME_TOKEN_SECRET` 时生效，否则使用进程级 32 字节 CSPRNG 随机密钥）；
   - `Server/DfoServer/Game/Fame/fame_rules.json` 与 `Server/DfoServer/Resources/Fame/fame_rules.json` 当前内容一致，运行时以 `Resources/Fame/fame_rules.json`（或 `DNFBRIDGE_FAME_RULES_PATH`）为准，为避免影响既有引用暂保留原目录布局。
6. **许可证与公开治理补齐**：新增 `LICENSE`（`GPL-3.0-only`，与姊妹仓库 `Cec1c/ServerS5A3` 对齐）、补齐 `THIRD-PARTY.md` 全部依赖声明，并建立双语 `README`、`CONTRIBUTING.md`、`SECURITY.md`、`CODE_OF_CONDUCT.md`、`.github/` 模板与 `ci.yml`。

## 未包含的内容

- 正式或测试玩家数据库、账号角色存档、迁移源库及数据库备份；
- 部署凭据、生产服务器地址与连接配置、管理令牌、证书或私钥；
- 游戏客户端 EXE、桌面启动器、`Script.pvf`、`DisplayCompat.world.json`、运行日志和网络抓包；
- 编译输出（`bin/`、`obj/`、`target/`、`__pycache__/`）与 NuGet/Cargo 本地缓存。
