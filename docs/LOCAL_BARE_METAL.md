# 无 Docker 本地 / 裸机运行指南

日常与多人正式部署请优先采用 [Docker + MariaDB 部署指南](DOCKER_DEPLOYMENT.md)。当您的本机没有 Docker 环境、需要在 Windows / Linux 宿主机直接编译调试，或希望快速单机尝鲜时，可直接使用仓库根目录同步升级后的 `start-server.bat`（Windows）与 `start-server.sh`（Linux / macOS）在裸机运行。

> [!IMPORTANT]
> 本仓库仅提供服务端与配套工具源码，不携带客户端程序、`Script.pvf` 或 `DisplayCompat.world.json`。运行前请先准备与客户端版本匹配的 `Script.pvf`。

## 1. 环境要求

| 组件 | 要求 | 说明 |
| --- | --- | --- |
| **.NET 10 SDK** | 稳定版 `10.0.x`（见 [global.json](../global.json)） | 必选，[微软官方下载](https://dotnet.microsoft.com/download/dotnet/10.0)；如使用便携版 SDK 可通过 `S5A9_DOTNET` 指定 `dotnet` 路径 |
| **MariaDB** | `10.11+` | **默认且推荐**（支持行级锁并发与后续持续维护）；仅单机尝鲜可暂时改用 SQLite 回退 |
| **Rust 工具链** | `1.85+`（可选） | 仅在需要独立编译 `Tools/PartyRelaySidecar` 零 GC UDP 中转边车时安装 |
| **游戏资源** | 客户端匹配的 `Script.pvf` | 必选；如有同版本 `DisplayCompat.world.json` 放于同目录会被启动脚本自动探测 |

## 2. 放置 `Script.pvf`

将与客户端匹配的 `Script.pvf` 放入以下任一位置（启动脚本按顺序自动探测，也可通过环境变量 `S5A9_PVF_PATH` 显式指定）：

1. `./runtime/resources/Script.pvf`（推荐，与 Docker 布局完全一致）
2. `./Script.pvf`
3. `./Data/Pvf/Script.pvf`

如果 `Script.pvf` 同目录存在 `DisplayCompat.world.json`，启动脚本会自动附带 `--display-world-path` 加载。

首次运行 `start-server.bat` 或 `start-server.sh` 时，若尚未存在 `Server/DfoServer/bin/Release/net10.0/DfoServer.dll`，脚本会自动执行 `dotnet build ServerS5A9.slnx -c Release` 完成构建；调试期可通过 `S5A9_BUILD_CONFIG=Debug` 切换。

## 3. 启动方案

### 方案 A（推荐）：本机 MariaDB 10.11+

适合多人联机、局域网/云服务器裸机部署及长期留档。

#### 第一步：创建业务库与账号

使用 `mariadb` / `mysql` 客户端执行（请将 `change_me` 替换为高强度随机密码）：

```sql
CREATE DATABASE IF NOT EXISTS dnf95
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_bin;

CREATE USER IF NOT EXISTS 'dnf95'@'127.0.0.1' IDENTIFIED BY 'change_me';
GRANT ALL PRIVILEGES ON dnf95.* TO 'dnf95'@'127.0.0.1';
FLUSH PRIVILEGES;
```

#### 第二步：配置环境变量并启动

启动脚本默认采用 `S5A9_STORAGE_PROVIDER=MariaDb`，并通过进程环境变量 `S5A9_MARIADB_CONNECTION` 注入连接串，**不会在命令行参数或终端日志中回显密码**。

**Windows（命令提示符 `cmd.exe`）：**

```bat
set "S5A9_DB_PASSWORD=change_me"
rem 如需自定义地址或库名（以下均为默认值，可按需修改）：
rem set "S5A9_DB_HOST=127.0.0.1"
rem set "S5A9_DB_PORT=3306"
rem set "S5A9_DB_NAME=dnf95"
rem set "S5A9_DB_USER=dnf95"
start-server.bat
```

**Windows（PowerShell）：**

```powershell
$env:S5A9_DB_PASSWORD = "change_me"
.\start-server.bat
```

**Linux / macOS（`bash`）：**

```bash
chmod +x start-server.sh
export S5A9_DB_PASSWORD="change_me"
# 可选：自定义主机/端口/库名/账号，或直接导出 S5A9_MARIADB_CONNECTION
./start-server.sh
```

首次启动时默认 `S5A9_MARIADB_SCHEMA_CHECK=AutoInit`，会自动初始化全部 `292` 张业务表与触发器（`SaveVersion = 225`）；建表完成后建议后续设置为 `S5A9_MARIADB_SCHEMA_CHECK=Strict`。

> [!TIP]
> **局域网或公网多人开放**：默认仅监听并对外宣称 `127.0.0.1`。多人联机时设置 `S5A9_SERVER_IP=192.168.1.100`（替换为宿主机可达 IPv4），脚本会自动将监听地址切换为 `0.0.0.0`；如服务器位于 NAT 后，另设 `S5A9_PUBLIC_ADDRESS=203.0.113.10`（公网 IPv4）供 UDP 组队中转下发。

---

### 方案 B（仅限单机尝鲜）：无 MariaDB 的 SQLite 快捷回退

> [!WARNING]
> **SQLite 后端已停止维护，仅作无 Docker、无 MariaDB 环境下的单机尝鲜与历史留档。** 多人服或长期存档请务必使用方案 A（MariaDB）或 [Docker + MariaDB](DOCKER_DEPLOYMENT.md)；日后如需迁移，可使用 `Tools/DbMigrate/migrate_sqlite_to_mariadb.py` 无损迁入 MariaDB。

将 `S5A9_STORAGE_PROVIDER` 设为 `Sqlite` 即可免装数据库一键拉起，脚本会自动创建独立的 `runtime/sqlite-data`（存放 `game.db`）与 `runtime/logs`：

**Windows（`cmd.exe`）：**

```bat
set "S5A9_STORAGE_PROVIDER=Sqlite"
start-server.bat
```

**Windows（PowerShell）：**

```powershell
$env:S5A9_STORAGE_PROVIDER = "Sqlite"
.\start-server.bat
```

**Linux / macOS（`bash`）：**

```bash
S5A9_STORAGE_PROVIDER=Sqlite ./start-server.sh
```

## 4. 默认端口、内置测试账号与常用参数

### 默认端口与频道标识

`start-server.bat` 与 `start-server.sh` 默认端口与 Docker 主线完全一致（默认频道列表来自 `Server/DfoServer/Resources/channel.txt`，**默认 `ChannelServerId = 2`**）：

| 端口 / 协议 | 环境变量 | 默认值 | 用途与暴露建议 |
| --- | --- | --- | --- |
| 频道服务 | `S5A9_CHANNEL_PORT` | `23100/tcp` | 玩家登录器引导入口（`ChannelServerId = 2`） |
| 主游戏服务 | `S5A9_GAME_PORT` | `23101/tcp` | 主游戏连接端口 |
| Native 传输 | `S5A9_NATIVE_PORT` | `23106/tcp` | 客户端 Native 独立传输端口 |
| 频道分类入口 | `S5A9_CHANNEL_ENTRY_PORT_BASE` | `23300/tcp` | 连续分配 42 个频道入口端口（`23300–23341`） |
| 组队 UDP 中转 | `S5A9_PARTY_RELAY_BASE_PORT` / `POOL` | `30000–30063/udp` | 内置模式 64 端口中转池（`Sidecar` 模式可配 `30200+`） |
| 客户端网页 / 虚拟点券页 | `S5A9_RECHARGE_WEB_PORT` | `23104/tcp` | 游戏内嵌网页与虚拟点券模拟页；公网服请隔离 |
| GM 管理 API（`/api/*`） | `S5A9_GM_WEB_PORT` + `S5A9_GM_TOKEN` | `0`（默认关闭） | 供 [PurpleMagic](PURPLEMAGIC_GUIDE.md) 接入；开启后仅限内网/隧道访问 |
| 独立 HTTPS 注册 | `S5A9_REGISTRATION_PORT` + `S5A9_REGISTRATION_CERTIFICATE` | `0`（默认关闭） | 配合 `S5A9_AUTO_REGISTER=Off` 使用 PKCS#12 证书对外注册 |

### 内置测试账号与自动建号

- **内置开发测试账号**：`10000` / 密码 `123456`（凭据定义见 `Server/DfoServer/Game/Auth/LoginCredentials.cs`）。
- **自动建号开关**：默认 `--auto-register On`（环境变量 `S5A9_AUTO_REGISTER`），本机尝鲜时在登录器直接输入任意新账号（1–30 位 ASCII 字母/数字/下划线/短横线）即可首次登录自动创建账号。
- **公网服加固**：对外开放前务必设为 `S5A9_AUTO_REGISTER=Off`，禁用或重置开发账号 `10000`，改由独立 HTTPS 注册接口或受保护的管理 API 建号，详见 [SECURITY.md](../SECURITY.md)。

### 审计日志与 `--file-logs On` 说明

`DfoServer` 进程内部默认 `--file-logs Off`，若未开启文件日志，GM 管理写操作的审计文件（`gm-audit.jsonl`）不会落盘，导致 `GET /api/audit` 返回空列表。本仓库的 `start-server.bat` 与 `start-server.sh` 已默认传入 **`--file-logs On`**（可通过 `S5A9_FILE_LOGS` 覆盖），确保对接 PurpleMagic 时全部写操作实时记录审计；如您手工直接执行 `dotnet DfoServer.dll` 启动管理 API，请务必显式附加 `--file-logs On`。

### 透传诊断与自测命令

启动脚本会自动透传诊断类子命令，不会附带启动参数：

```bash
./start-server.sh --help
./start-server.sh --selftest-admin
./start-server.sh --selftest-tcp-list-json
```

## 5. 优雅停服与常见问题排查

### 优雅停服

服务端就绪后会在日志目录（默认 `runtime/logs/`）写出 `ready.json`。需要停服时请使用以下任一方式确保数据安全落盘：

1. 在运行终端按 **`Ctrl+C`**；
2. 向日志目录创建一个名为 `stop.request` 的文件（例如 `echo stop > runtime/logs/stop.request`），服务端监听到文件后会自动优雅退出。

> [!NOTE]
> 使用 `stop.request` 停服后，再次启动前请先删除 `runtime/logs/stop.request`，否则 `DfoServer` 会主动阻止重启并提示 `Remove prior stop.request before starting a new run`。

### 常见问题排查

- **提示 `Script.pvf was not found`**：确认已将客户端匹配的 `Script.pvf` 放入 `./runtime/resources/Script.pvf` 或 `./Script.pvf`，或已导出 `S5A9_PVF_PATH`。
- **提示找不到 `dotnet`**：确认已安装 .NET 10 SDK 并加入 `PATH`；若使用解压式便携版 SDK，可设置环境变量 `S5A9_DOTNET` 指向对应 `dotnet` 可执行文件。
- **端口绑定失败**：检查宿主机是否已有旧 `DfoServer` 进程或其它服务占用 `23100`、`23101`、`23106`、`23300–23341` 或 `30000–30063/udp`，必要时通过对应的 `S5A9_*_PORT` 环境变量整体平移端口段。
- **MariaDB 连接失败或乱码**：确认数据库已启动、监听 `127.0.0.1:3306`、账号授权主机匹配且库排序规则为 `utf8mb4_bin`。
- **GM 管理后台审计记录为空**：确认服务端启动参数包含 `--file-logs On`（使用 `start-server.bat/.sh` 时默认开启），并检查数据目录是否生成 `gm-audit.jsonl`。
- **客户端登录器与 GM 后台接入**：请继续阅读 [PurpleMagic 登陆器与 GM 平台配套指南](PURPLEMAGIC_GUIDE.md)。
