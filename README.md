<div align="center">

<img src="docs/images/readme-mascot.jpg" alt="ServerS5A9 DNF95 .NET 10 游戏服务端" width="380">

# ServerS5A9

[![语言：C# / .NET 10](https://img.shields.io/static/v1?label=%E8%AF%AD%E8%A8%80&message=C%23%20%2F%20.NET%2010&color=512BD4&style=flat-square&logo=dotnet&logoColor=white)](global.json) [![边车：Rust 2021](https://img.shields.io/static/v1?label=%E8%BE%B9%E8%BD%A6&message=Rust%202021&color=DEA584&style=flat-square&logo=rust&logoColor=white)](Tools/PartyRelaySidecar/Cargo.toml) [![存储：SQLite & MariaDB](https://img.shields.io/static/v1?label=%E5%AD%98%E5%82%A8&message=SQLite%20%26%20MariaDB&color=003545&style=flat-square&logo=mariadb&logoColor=white)](Server/DfoServer/Sqlite/mariadb_schema.sql) [![CI](https://img.shields.io/github/actions/workflow/status/Cec1c/ServerS5A9/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Cec1c/ServerS5A9/actions/workflows/ci.yml) [![许可：GPL-3.0](https://img.shields.io/static/v1?label=%E8%AE%B8%E5%8F%AF&message=GPL-3.0&color=2563EB&style=flat-square)](LICENSE) [![Stars](https://img.shields.io/github/stars/Cec1c/ServerS5A9?style=flat-square&label=stars)](https://github.com/Cec1c/ServerS5A9/stargazers)

面向 DNF 95 国服向（S5A9 / CP936 简体中文客户端）的独立 C# / .NET 10 游戏服务端，支持 SQLite 与 MariaDB 10.11+ 双存档后端、Rust 零 GC 组队 UDP 中转边车、独立只读 PVF 解析库与编译期分层架构检查。

[English](README.en.md) ｜ [快速开始](#快速开始) ｜ [架构与模块](#架构与模块) ｜ [已知边界](docs/KNOWN_ISSUES.md) ｜ [参与贡献](CONTRIBUTING.md) ｜ [DNF90 姊妹仓 ServerS5A3](https://github.com/Cec1c/ServerS5A3)

</div>

> [!NOTE]
> `ServerS5A9` 是面向 **DNF 95 国服向（S5A9 / CP936 简体中文客户端）** 的独立 C# / .NET 10 服务端仓库（聊天与文本编码以 CP936 为主，纯日服 CP932 客户端需额外适配，不能直接互换），与 Go 编写的 DNF 90 姊妹仓库 [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3) 在协议、数据表与技术栈上彼此独立。本仓库**仅包含服务端与配套工具源码**，不携带游戏客户端可执行文件、桌面启动器、`Script.pvf`、`DisplayCompat.world.json` 或玩家存档。

## 核心能力与亮点

- **完整 95 级领域建模**：`Server/DfoServer/Game` 涵盖 44 个业务子域，覆盖角色、背包/装备/强化增幅、任务链、冒险团与远征、拍卖行与金币寄售、公会与公会仓库、结婚、决斗场、战令（BattlePass），以及安徒恩、卢克、超时空漩涡（Fiendwar）、普雷·伊希斯（Prey-Isys）、魔界大战（TagEvildom）、帝国竞技场、强者之路、星河裂缝等 95 阶段核心玩法。
- **SQLite / MariaDB 10.11+ 双存储引擎**：默认 SQLite（`SaveVersion = 225`，`292` 张表）开箱零配置运行与回归；高并发部署可通过 `--storage-provider MariaDb` 无缝切至 MariaDB InnoDB 行级锁并发，并提供 `Tools/DbMigrate/` 只读迁移脚本与三层无损校验（全表行数、核心资产聚合、非空表逐行 SHA-256）。
- **内置 C# 与 Rust 零 GC 双模 UDP 组队中转**：默认开启每队/决斗房独立端口转发（支持同运营商 `/16` CGNAT 出口切换与静默超时重绑）；生产高并发可切换 `--party-relay-mode Sidecar`，将热路径卸载到 `Tools/PartyRelaySidecar`（Rust 2021 + Tokio + socket2，支持 Linux `musl` 静态编译）。
- **独立只读 `PvfLib` 与编译期 Roslyn 架构守卫**：`Tools/PvfLib` 无业务依赖解析 `nkpi` 与 `protected_nkpi` 归档并提供字节预算 LRU 缓存；`Tools/ArchitectureCheck` 作为 Roslyn 分析器随构建运行（`TreatWarningsAsErrors=true`），约束 `Game` / `GameWorld` / `Network` / `Persistence` 分层边界。
- **内嵌管理与扩展网页模块**：集成改编自 `S5A9GmTool`（MIT）的本地/令牌门控 GM 工作台（默认关闭 `--gm-web-port 0`），以及名望排行（Fame）、小悦账号统计与排行（Lane4）、赛丽亚拉新邀请（Invite）和啄木鸟反作弊举报（Woodpecker）模块。

## 与 `ServerS5A3` 的关系与差异

| 对比项 | [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3)（DNF 90） | `Cec1c/ServerS5A9`（DNF 95，本仓库） |
| --- | --- | --- |
| 目标版本 | DNF 90（`official-24.9`） | DNF 95 国服向（S5A9 / CP936 简体中文客户端，等级上限 95，`SaveVersion = 225`） |
| 服务端主栈 | Go 1.26.5 + MariaDB 11.8 + Docker Linux | C# / .NET 10 + Rust 2021 边车 + SQLite / MariaDB 10.11+ |
| 95 阶段新增体系 | 90 版本团本与副本体系 | 哈林 / 泰波尔斯 / 超时空漩涡 / 普雷·伊希斯 / 魔界大战 / 帝国竞技场 / 强者之路 / 战令 |
| 组队 UDP 中转 | Go 进程内联机转发 | 内置 C# + 可选独立 Rust `dnf95-party-relay` 边车 |
| GM 与扩展入口 | 公开仓剥离 GM，使用独立 `PurpleMagic` | 源码内嵌 `GmWeb/`（默认关闭）与名望 / 邀请 / 啄木鸟 / 小悦模块 |

## 快速开始

### 前置依赖

- **必需**：稳定版 **.NET 10 SDK**（见 [global.json](global.json)，仅安装 Runtime 无法编译；首次还原需要访问 NuGet）。
- **运行游戏必需的外部资源**：自行准备匹配客户端版本的 `Script.pvf`（建议记录 SHA256 以保证复现一致）；如需匹配客户端几何显示效果，可另备 `DisplayCompat.world.json`（未提供时服务端使用空几何覆盖）。
- **可选组件**：Rust 1.85+（编译 `Tools/PartyRelaySidecar`）、MariaDB 10.11+ 与 Python 3.10+ / `PyMySQL`（生产双后端迁移）。

### 1. 编译解决方案与运行架构检查

构建不需要游戏 PVF 或现有数据库：

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
```

### 2. 本地 SQLite 模式启动（隔离目录）

服务端的相对资源路径默认基于程序集所在目录解析，建议所有路径均传绝对路径，且每次本地试跑使用独立运行目录以避免残留 `Logs/stop.request` 阻止启动。

Windows PowerShell 示例（先将 `<PATH_TO_SCRIPT_PVF>` 替换为本机真实 `Script.pvf` 路径）：

```powershell
$root = (Get-Location).Path
$pvf = (Resolve-Path '<PATH_TO_SCRIPT_PVF>').Path
$run = Join-Path $root ('runtime\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $run -ErrorAction Stop | Out-Null
$dll = Join-Path $root 'Server\DfoServer\bin\Release\net10.0\DfoServer.dll'
$resources = Join-Path $root 'Server\DfoServer\Resources'

dotnet $dll `
  --listen-ip 127.0.0.1 --server-ip 127.0.0.1 --public-address 127.0.0.1 `
  --channel-port 15100 --game-port 15101 --native-port 15106 --channel-entry-port-base 15300 `
  --party-relay On --party-relay-base-port 15200 --party-relay-pool 64 `
  --gm-port 0 --gm-web-port 0 --registration-port 0 --recharge-web-port 15104 `
  --pvf-path $pvf --resources-dir $resources `
  --data-dir "$run\Data" --log-dir "$run\Logs" --file-logs On
```

正常停服方式：按 `Ctrl+C`，或在另一终端向该次运行目录的 `Logs/stop.request` 写入空文件并等待进程退出。已有 `start-server.bat` / `start-server.sh` 保留 Debug 回退入口（使用前需先执行 `dotnet build ServerS5A9.slnx -c Debug`）。

> [!WARNING]
> **公网部署前必读安全边界**：源码默认保留开发账号 `10000` 及演示口令摘要（见 `Server/DfoServer/Game/Auth/LoginCredentials.cs`），登录接口支持未知账号自动建号；此外 `--recharge-web-port` 默认监听 `23104`（游戏内虚拟点券与黑钻票据模拟页，不连接第三方真实支付）。切勿在未处理默认开发登录、未隔离或关闭 `23104`、未配置 `--gm-token` 与 HTTPS 注册证书前直接面向公网暴露服务；详细核查清单见 [SECURITY.md](SECURITY.md)。

### 3. 切换 MariaDB 10.11+ 后端与数据迁移（可选）

高并发环境建议从 SQLite 迁移至 MariaDB 10.11+ InnoDB：

```bash
# 1) 如需从 SQLite DDL 清单重新生成 mariadb_schema.sql
python Tools/DbMigrate/generate_mariadb_schema.py

# 2) 将已有 SQLite game.db 幂等迁移至 MariaDB 并执行三层无损校验（只读打开源库）
python Tools/DbMigrate/migrate_sqlite_to_mariadb.py \
  --sqlite /path/to/game.db \
  --host 127.0.0.1 --port 3306 --user <DB_USER> --password <DB_PASSWORD> --database dnf95 \
  --init-schema --schema Server/DfoServer/Sqlite/mariadb_schema.sql

# 3) 启动服务端切换 MariaDB 后端（连接串亦可经环境变量 S5A9_MARIADB_CONNECTION 注入）
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll \
  --storage-provider MariaDb \
  --mariadb-connection-string "Server=127.0.0.1;Port=3306;Database=dnf95;Uid=<DB_USER>;Pwd=<DB_PASSWORD>;" \
  --mariadb-schema-check Strict \
  --pvf-path /path/to/Script.pvf --resources-dir ./Server/DfoServer/Resources
```

### 4. 编译并接入 Rust 组队 UDP 中转边车（可选）

```bash
# 编译并运行边车单元测试
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
cargo build --manifest-path Tools/PartyRelaySidecar/Cargo.toml --release --locked

# 启动边车（Linux 默认监听 unix:///run/dnf95/party-relay.sock；Windows 可传 http://127.0.0.1:29999）
./Tools/PartyRelaySidecar/target/release/dnf95-party-relay \
  --bind-ip 0.0.0.0 --public-address <PUBLIC_IPV4> \
  --base-port 30000 --pool-size 128 --rebind-timeout 60 \
  --control unix:///run/dnf95/party-relay.sock
```

然后在 `DfoServer` 启动参数追加：

```text
--party-relay On --party-relay-mode Sidecar --party-relay-endpoint unix:///run/dnf95/party-relay.sock
```

## 架构与模块

| 路径 | 职责说明 |
| --- | --- |
| `Server/DfoServer/Application` | CLI 参数解析（`ServerCommand.cs`）与入口调度 |
| `Server/DfoServer/Game` | 44 个核心业务域（账号认证、角色、背包、任务、冒险团、拍卖行、公会、战令、决斗场、团本、名望、邀请、啄木鸟等） |
| `Server/DfoServer/GameWorld` | 由 `Script.pvf` 解析构建的只读游戏世界目录与规则 |
| `Server/DfoServer/Network` | 协议解析（`Parsers`）、处理（`Handlers`）、封包构建（`Builders`）、视图投影（`Projection`）、管理端与 UDP 中转 |
| `Server/DfoServer/Persistence`、`Sqlite` | SQLite / MariaDB 双后端仓储、225 版迁移逻辑、SQL 翻译器与建表 DDL |
| `Server/DfoServer/Lane4` | 小悦账号统计、账号排行与每日活跃度扩展子系统 |
| `Server/DfoServer/GmWeb`、`InviteWeb`、`WoodpeckerWeb`、`Resources` | 随主程序嵌入或复制的网页与静态规则资源 |
| `Server/DfoServer/SelfTests` | 单元、架构、资源及隔离 TCP 回归测试代码（1,609 个 `.cs`） |
| `Tools/PvfLib` | 面向 .NET 10 的独立只读 PVF 解析库（详阅 [Tools/PvfLib/README.md](Tools/PvfLib/README.md)） |
| `Tools/ArchitectureCheck` | 编译期 Roslyn 分层依赖分析器及其 21 项自测断言 |
| `Tools/PartyRelaySidecar` | Rust 2021 独立零 GC UDP 组队中转边车（`dnf95-party-relay`） |
| `Tools/DbMigrate` | SQLite → MariaDB Schema 生成器与三层校验无损迁移工具 |
| `scripts/check_public_hygiene.py` | 公开仓库安全与脱敏守卫脚本（CI 自动执行） |

## 测试、验证与已知边界

> [!IMPORTANT]
> 本仓库如实归档了 `2026-12-03` 历史导出基线的已知验证边界（**该历史结果仅供基线参考，不代表当前提交的 `.NET 10` 实跑结果**）：在 `2026-12-03` 基线上无 PVF 执行 `--selftest-core` 曾停在 `PreyTeamProtocolTests.cs:117`（普雷创建者默认位置断言，退出码 1）；超时空漩涡已完成黑白世界入口展示与多项专项 TCP 断言，但完整 4 人及完整黑白 Boss 流程仍待实机验收。当前提交的 `.NET 10` 构建与自测请以实际 `.NET 10 SDK` 环境或 GitHub Actions `dotnet-verify` 实跑结果为准；详查 [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) 与 [docs/VALIDATION.md](docs/VALIDATION.md)，提交验收时请如实区分 `PASS`、`FAIL` 与 `SKIP`。

常用只读及隔离验证命令：

```bash
# 1. 编译期分层分析器自测
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build

# 2. 导出 TCP 测试注册表（只读，不启动监听或建库）
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json

# 3. 无 PVF 核心自测（对照 docs/VALIDATION.md 记录首个失败与 SKIP）
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-core

# 4. 持有匹配 Script.pvf 时执行定向 TCP 回归组
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --pvf-path /path/to/Script.pvf --selftest-tcp fiendwar-board-rules,fiendwar-recovery

# 5. Rust 边车单测与仓库卫生守卫
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
python scripts/check_public_hygiene.py
```

## 文档索引

| 主题 | 文档 |
| --- | --- |
| 版本基线、Dec 8–9 演进与脱敏说明 | [docs/SOURCE_BASELINE.md](docs/SOURCE_BASELINE.md) |
| 已知问题、普雷断言与漩涡排查入口 | [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) |
| 本地与历史基线验证记录 | [docs/VALIDATION.md](docs/VALIDATION.md) |
| 只读 PVF 解析库设计与缓存说明 | [Tools/PvfLib/README.md](Tools/PvfLib/README.md) |
| 参与贡献、分支规范与验证要求 | [CONTRIBUTING.md](CONTRIBUTING.md) |
| 安全策略与公网部署加固清单 | [SECURITY.md](SECURITY.md) |
| 行为准则与第三方许可声明 | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) · [THIRD-PARTY.md](THIRD-PARTY.md) |

## 致谢与许可证

- 感谢 `S5A9GmTool` 作者 **rewio**（MIT License）在 GM 工作台与 NPK 图像解析模块上的开源工作，以及 `Boost.Random`（BSL-1.0）与各上游 .NET / Rust 开源依赖作者。完整第三方声明与外部资源边界见 [THIRD-PARTY.md](THIRD-PARTY.md)。
- 本项目采用 **GNU General Public License v3.0（GPL-3.0-only）** 开源，完整条款见 [LICENSE](LICENSE)。
