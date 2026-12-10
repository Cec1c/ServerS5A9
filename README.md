<div align="center">

<img src="docs/images/readme-mascot.jpg" alt="ServerS5A9 DNF95 .NET 10 游戏服务端" width="380">

# ServerS5A9

[![部署：Docker](https://img.shields.io/static/v1?label=%E9%83%A8%E7%BD%B2&message=Docker&color=2496ED&style=flat-square&logo=docker&logoColor=white)](docs/DOCKER_DEPLOYMENT.md) [![数据库：MariaDB 10.11+](https://img.shields.io/static/v1?label=%E6%95%B0%E6%8D%AE%E5%BA%93&message=MariaDB%2010.11%2B&color=003545&style=flat-square&logo=mariadb&logoColor=white)](Server/DfoServer/Sqlite/mariadb_schema.sql) [![语言：C# / .NET 10](https://img.shields.io/static/v1?label=%E8%AF%AD%E8%A8%80&message=C%23%20%2F%20.NET%2010&color=512BD4&style=flat-square&logo=dotnet&logoColor=white)](global.json) [![边车：Rust 2021](https://img.shields.io/static/v1?label=%E8%BE%B9%E8%BD%A6&message=Rust%202021&color=DEA584&style=flat-square&logo=rust&logoColor=white)](Tools/PartyRelaySidecar/Cargo.toml) [![CI](https://img.shields.io/github/actions/workflow/status/Cec1c/ServerS5A9/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Cec1c/ServerS5A9/actions/workflows/ci.yml) [![许可：GPL-3.0](https://img.shields.io/static/v1?label=%E8%AE%B8%E5%8F%AF&message=GPL-3.0&color=2563EB&style=flat-square)](LICENSE) [![Stars](https://img.shields.io/github/stars/Cec1c/ServerS5A9?style=flat-square&label=stars)](https://github.com/Cec1c/ServerS5A9/stargazers)

面向 DNF 95 版本的开源 C# / .NET 10 游戏服务端，默认采用 **Docker + MariaDB 10.11+** 多人架构，内置 Rust 零 GC 组队 UDP 中转边车、独立只读 PVF 解析库与编译期 Roslyn 分层架构守卫。

[English](README.en.md) ｜ [实机演示](#实机演示) ｜ [资源与快速部署](#快速开始客户端资源与部署方式) ｜ [推荐配套 PurpleMagic](#推荐配套生态purplemagic) ｜ [架构与模块](#架构与模块) ｜ [参与贡献](CONTRIBUTING.md)

</div>

> [!NOTE]
> 本仓库仅包含服务端与配套工具源码，默认采用简体中文（CP936）字符编码，不携带游戏客户端可执行文件、桌面登录器、`Script.pvf`、`DisplayCompat.world.json` 或玩家存档。日常与多人部署请使用 **Docker + MariaDB** 主线；旧版 SQLite 仅作历史边缘留档，**后续更新不再支持和维护 SQLite**。

## 95 版本核心玩法与架构亮点

- **决战！魔界风云与 95 阶段终局内容**：完整覆盖 95 级成长与终局玩法，包括 **魔界大战（TagEvildom）**、**普雷·伊希斯团本（Prey-Isys）**、**超时空漩涡（Fiendwar）**、**哈林 / 泰波尔斯 / 代号：希望 / 魔界裂缝**、**帝国竞技场**、**强者之路**、**星河裂缝**，以及安徒恩与卢克团本。
- **丰富的城镇与账号体系**：`Server/DfoServer/Game` 涵盖 44 个业务子域，支持 **一键换装**、**伤害统计**、**战令（BattlePass）**、**冒险团与远征**、**拍卖行与金币寄售**、**公会与公会仓库**、**收集箱 / 史诗图鉴 / 皮肤仓库 / 物品租赁**、结婚与决斗场。
- **Docker + MariaDB 10.11+ 多人高并发主线**：开箱提供多阶段 `Dockerfile` 与 `docker-compose.yml`，默认对接 MariaDB InnoDB 行级锁并发（`SaveVersion = 225`，`292` 张业务表，`READ COMMITTED` + `utf8mb4_bin`），并附带 `Tools/DbMigrate/` 供历史 SQLite 存档一次性无损迁入 MariaDB。
- **双模 UDP 组队中转（内置 C# + Rust 零 GC 边车）**：每支队伍/决斗房分配独立 UDP 转发端口，支持同运营商 `/16` CGNAT 平滑切换与静默超时重绑；多人高峰可通过 Docker `--profile sidecar` 一键切换至 `Tools/PartyRelaySidecar`（Rust 2021 + Tokio + socket2）。
- **独立只读 `PvfLib` 与编译期 Roslyn 架构守卫**：`Tools/PvfLib` 零服务端依赖解析 `nkpi` / `protected_nkpi` 归档并提供字节预算 LRU 缓存；`Tools/ArchitectureCheck` 随构建自动校验分层依赖边界（`TreatWarningsAsErrors=true`）。

## 实机演示

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/showcase-pandemonium-war.jpg" alt="决战！魔界风云 版本加载实机画面" width="100%"><br>
      <sub><b>决战！魔界风云（魔界大战）</b> — 第五季终章版本入口实机</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/showcase-prey-isys-clear.jpg" alt="普雷·伊希斯团本 S 级通关实机结算" width="100%"><br>
      <sub><b>普雷·伊希斯团本</b> — 实机 S 级通关结算</sub>
    </td>
  </tr>
  <tr>
    <td align="center" colspan="2">
      <img src="docs/images/showcase-system-menu.jpg" alt="城镇与系统菜单实机：一键换装、伤害统计、拍卖行、金币寄售、再战魔界与攻坚商店" width="76%"><br>
      <sub><b>城镇与完整系统菜单</b> — 一键换装 · 伤害统计 · 拍卖行 · 金币寄售 · 皮肤仓库 · 收集箱 · 再战魔界 · 攻坚商店</sub>
    </td>
  </tr>
</table>

## 推荐配套生态（PurpleMagic）

本仓库聚焦游戏服务端本体。**强烈推荐使用 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic) 作为配套 GM 管理平台与玩家登录器**，完整配置与对接步骤请查阅 **[docs/PURPLEMAGIC_GUIDE.md](docs/PURPLEMAGIC_GUIDE.md)**：

- **推荐 GM 工具**：旧版内嵌 `/gm/*` GM 管理网页已从 `DfoServer` 剥离并归档至 [archive/legacy-gmweb/](archive/legacy-gmweb/README.md)（不再编译、不再维护）。服务端保留受 `--gm-web-port` 与 `S5A9_GM_TOKEN` 保护的纯 JSON 管理接口（契约见 [docs/ADMIN_API_V1.md](docs/ADMIN_API_V1.md)），供 **PurpleMagic** 的 `PlayerGateway` + `GMService` 安全接入。
- **推荐登录器**：玩家注册、更新分发、90/95 端配置隔离与本机尝鲜直连推荐使用 **PurpleMagic** 登录器，本仓库不再内建桌面启动器。

## 快速开始：客户端资源与部署方式

### 客户端与配套尝鲜资源

> [!TIP]
> **尝鲜客户端与配套资源包（百度网盘）**：[点击获取测试客户端及配套尝鲜包](https://pan.baidu.com/s/1x1lJLUzGcAcLITHDIb4C0Q?pwd=CCCC)（提取码：**`CCCC`**）
>
> 本源码仓库自身**不包含**任何游戏客户端可执行文件、`Script.pvf`、`DisplayCompat.world.json` 等第三方版权资产；上方网盘仅提供测试客户端与配套尝鲜资源，供本地搭建与体验参考。

### 选择部署与配套指南

- **Docker + MariaDB 部署指南（默认推荐）**：[docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md) — 多人及日常正式运行主线，含端口表、备份恢复与 Rust 边车扩容。
- **无 Docker 本地 / 裸机运行指南**：[docs/LOCAL_BARE_METAL.md](docs/LOCAL_BARE_METAL.md) — 根目录 `start-server.bat`（Windows）与 `start-server.sh`（Linux / macOS）已同步升级，默认对接本机 MariaDB 10.11+，亦提供 `S5A9_STORAGE_PROVIDER=Sqlite` 单机尝鲜快捷回退。
- **PurpleMagic 登陆器与 GM 配套指南**：[docs/PURPLEMAGIC_GUIDE.md](docs/PURPLEMAGIC_GUIDE.md) — 覆盖单机直连登陆器、多人 `LauncherHub`、以及 `PlayerGateway` + `GMService` 接入实操。

### 方式一：Docker + MariaDB（默认主线）

#### 1. 准备 `Script.pvf` 与环境变量

```bash
git clone https://github.com/Cec1c/ServerS5A9.git
cd ServerS5A9

mkdir -p runtime/resources runtime/data runtime/logs
# 放入与客户端版本匹配的 Script.pvf（如有 DisplayCompat.world.json 也可一并放入）
cp /path/to/Script.pvf runtime/resources/Script.pvf

cp .env.example .env
# 编辑 .env：务必替换 MARIADB_PASSWORD / MARIADB_ROOT_PASSWORD，
# 多人服务器将 S5A9_SERVER_IP 改为宿主机可达 LAN 或公网 IPv4
```

#### 2. 一键构建并拉起服务

```bash
# 默认模式（MariaDB 10.11 + ServerS5A9）
docker compose up -d --build

# 查看状态与启动日志
docker compose ps
docker compose logs -f servers5a9
```

如需在高并发多人团本场景启用独立 Rust 零 GC UDP 中转边车，在 `.env` 中设置 `S5A9_PARTY_RELAY_MODE=Sidecar`、`S5A9_PARTY_RELAY_BASE_PORT=30200`、`S5A9_PARTY_RELAY_POOL=128` 后执行：

```bash
docker compose --profile sidecar up -d
```

> [!WARNING]
> **公网部署前必读安全边界**：源码默认保留开发账号 `10000` 及演示口令摘要（见 `Server/DfoServer/Game/Auth/LoginCredentials.cs`），登录接口支持未知账号自动建号；`--recharge-web-port`（默认 `23104`，含客户端内嵌网页与虚拟点券模拟页，不接第三方真实支付）在 `docker-compose.yml` 中默认仅绑定 `127.0.0.1`。公网开放前务必处理开发登录、保持 `23104` / `23103` 隔离并为 PurpleMagic 配置高强度 `S5A9_GM_TOKEN` 与 HTTPS 反向代理，详见 [SECURITY.md](SECURITY.md)。

### 方式二：无 Docker 本地 / 裸机运行与源码构建

本机无 Docker 环境或需本地调试时，安装稳定版 **.NET 10 SDK**（见 [global.json](global.json)）后，将匹配的 `Script.pvf` 放入 `runtime/resources/Script.pvf`，直接运行已同步升级的 `start-server.bat` / `start-server.sh`（首次缺失产物会自动执行 `Release` 构建，默认启用 `--file-logs On` 保证 GM 审计落盘，完整步骤见 **[docs/LOCAL_BARE_METAL.md](docs/LOCAL_BARE_METAL.md)**）：

```bash
# 推荐：对接本机 MariaDB 10.11+（Linux / macOS；Windows 使用 start-server.bat）
export S5A9_DB_PASSWORD="change_me"
./start-server.sh

# 仅限单机尝鲜（无 MariaDB 快捷回退，SQLite 已停止维护）
S5A9_STORAGE_PROVIDER=Sqlite ./start-server.sh
```

手动编译与校验命令（含可选 Rust 1.85+ 边车单测）：

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
```

> **关于旧版 SQLite（已停止维护）**：历史版本遗留的 SQLite 代码仅作为单机尝鲜、边缘单测与迁移参照留档，**后续更新不再支持和维护 SQLite 后端**。如持有历史 `SaveVersion = 225` 的 `game.db`，请按 [docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md#附录旧版-sqlite已停止维护仅历史迁移留档) 使用 `Tools/DbMigrate/migrate_sqlite_to_mariadb.py` 一次性无损迁移至 MariaDB。

## 架构与模块

| 路径 | 职责说明 |
| --- | --- |
| `Dockerfile`、`docker-compose.yml`、`docker/` | 多阶段 `.NET 10 + Rust` 镜像构建、MariaDB 编排与非 root 容器入口 |
| `Server/DfoServer/Application` | CLI 参数解析（`ServerCommand.cs`）与入口调度 |
| `Server/DfoServer/Game` | 44 个核心业务域（角色、背包、任务、冒险团、拍卖行、公会、战令、决斗场、团本、魔界大战、名望等） |
| `Server/DfoServer/GameWorld` | 由 `Script.pvf` 解析构建的只读游戏世界目录与规则 |
| `Server/DfoServer/Network` | 协议解析、处理、封包构建、视图投影、`/api/*` 管理接口与 UDP 中转 |
| `Server/DfoServer/Persistence`、`Sqlite` | MariaDB 10.11+ 主线仓储、SQL 翻译器与建表 DDL（及历史 SQLite 留档） |
| `Server/DfoServer/Lane4`、`GmWeb`、`InviteWeb`、`WoodpeckerWeb`、`Resources` | 游戏内嵌客户端页、活跃度/排行/小悦统计及运行时规则资源 |
| `Server/DfoServer/SelfTests` | 单元、架构、资源及隔离 TCP 回归测试代码（1,609 个 `.cs`） |
| `Tools/PvfLib` | 面向 .NET 10 的独立只读 PVF 解析库（详阅 [Tools/PvfLib/README.md](Tools/PvfLib/README.md)） |
| `Tools/ArchitectureCheck` | 编译期 Roslyn 分层依赖分析器及其 21 项自测断言 |
| `Tools/PartyRelaySidecar` | Rust 2021 独立零 GC UDP 组队中转边车（`dnf95-party-relay`） |
| `Tools/DbMigrate` | 历史 SQLite → MariaDB DDL 生成器与三层校验无损迁移工具 |
| `archive/legacy-gmweb` | 已剥离归档的旧版内嵌 GM 网页（不再维护，改用 PurpleMagic） |
| `scripts/check_public_hygiene.py` | 公开仓库脱敏与安全卫生守卫脚本（CI 自动执行） |

## 测试、验证与已知边界

> [!IMPORTANT]
> 本仓库如实归档了 `2026-12-03` 历史导出基线的已知验证边界（**该历史结果仅供基线参考，不代表当前提交的 `.NET 10` 实跑结果**）：在 `2026-12-03` 基线上无 PVF 执行 `--selftest-core` 曾停在 `PreyTeamProtocolTests.cs:117`（普雷创建者默认位置断言，退出码 1）；超时空漩涡已完成黑白世界入口展示与多项专项 TCP 断言，但完整 4 人及完整黑白 Boss 流程仍待实机验收。当前提交的构建与镜像校验请以 GitHub Actions `CI` 实跑结果为准；详查 [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) 与 [docs/VALIDATION.md](docs/VALIDATION.md)。

常用只读与隔离校验命令：

```bash
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
python scripts/check_public_hygiene.py
```

## 文档索引

| 主题 | 文档 |
| --- | --- |
| Docker + MariaDB 部署指南（默认推荐）、端口表、备份与 SQLite 迁移 | [docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md) |
| 无 Docker 本地 / 裸机运行指南（`start-server.bat` / `start-server.sh`） | [docs/LOCAL_BARE_METAL.md](docs/LOCAL_BARE_METAL.md) |
| PurpleMagic 登陆器与 GM 平台配套指南 | [docs/PURPLEMAGIC_GUIDE.md](docs/PURPLEMAGIC_GUIDE.md) |
| S5A9 JSON 管理接口 v1 契约 | [docs/ADMIN_API_V1.md](docs/ADMIN_API_V1.md) |
| 版本基线、架构演进与脱敏说明 | [docs/SOURCE_BASELINE.md](docs/SOURCE_BASELINE.md) |
| 已知问题与团本排查入口 | [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) |
| 本地与历史基线验证记录 | [docs/VALIDATION.md](docs/VALIDATION.md) |
| 只读 PVF 解析库设计与缓存说明 | [Tools/PvfLib/README.md](Tools/PvfLib/README.md) |
| 旧版内嵌 GM 网页归档说明 | [archive/legacy-gmweb/README.md](archive/legacy-gmweb/README.md) |
| 参与贡献、安全加固与第三方许可 | [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md) · [THIRD-PARTY.md](THIRD-PARTY.md) |

## 致谢、许可证与相关项目

- 感谢 `S5A9GmTool` 作者 **rewio**（MIT License）在 NPK 图像解码与早期管理接口设计上的开源工作，以及 `Boost.Random`（BSL-1.0）与各上游 .NET / Rust / MariaDB 开源依赖作者。完整第三方声明与外部资产边界见 [THIRD-PARTY.md](THIRD-PARTY.md)。
- 本项目采用 **GNU General Public License v3.0（GPL-3.0-only）** 开源，完整条款见 [LICENSE](LICENSE)。
- 相关项目：推荐配套 GM 与登录器 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic) · DNF 90 参考仓 [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3)
