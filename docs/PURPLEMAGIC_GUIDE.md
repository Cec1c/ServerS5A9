# PurpleMagic 登陆器与 GM 平台配套指南

`ServerS5A9` 专注 DNF 95 服务端本体，不再内建桌面启动器与旧版内嵌 `/gm/*` 管理网页（历史网页已归档至 [archive/legacy-gmweb/](../archive/legacy-gmweb/README.md)）。官方推荐配套 **[Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)** 提供 95 级玩家登陆器与 Web GM 管理工作台。

---

## 一、玩家登陆器（推荐 `Cec1c/PurpleMagic`）

### 1. 本地单机尝鲜（本机直连版）

如果您已通过 [Docker + MariaDB](DOCKER_DEPLOYMENT.md) 或 [无 Docker 裸机脚本](LOCAL_BARE_METAL.md) 在本机拉起服务端，可直接使用 `PurpleMagic` 的 **单文件本机直连版 95 登陆器** 连接本机：

- **开箱直连本机**：默认连接 `127.0.0.1:23100`，`ChannelServerId = 2`（与 `Server/DfoServer/Resources/channel.txt` 默认值完全一致），免部署额外更新服（`LauncherHub`）。
- **兼容自备 / 自改 PVF**：本地调试替换自备 `Script.pvf` 时支持附加 `--skip-asset-hashes` 跳过资源摘要强校验。
- **严格 90 / 95 端隔离**：95 端通过 `D95Native.dll` 将客户端配置读写隔离在 Windows 用户的 `%LOCALAPPDATA%Low\DNF95\DNF.cfg`，并自动拒绝包含 `DNF.exe` 的 90 端目录，避免与 90 端同机共存时串乱配置或资源。
- **换号多开**：同一服务器下按账号防重复启动，支持切换不同账号同机多开（本机尝鲜默认 `--auto-register On`，可直接输入新账号或使用内置开发账号 `10000 / 123456` 登录）。

### 2. 多人线上服（完整发行包 + LauncherHub）

面向局域网或公网多人服时，请按上游完整指南构建带签名更新与注册能力的 95 发行包：

- **上游构建与配置文档**：[Cec1c/PurpleMagic · `launcher/S5A9.md`](https://github.com/Cec1c/PurpleMagic/blob/main/launcher/S5A9.md)

关键配置对齐点：

1. **客户端画像独立**：构建配置设置 `ServerProfile` 为 `s5a9`，使用与 90 端完全独立的发行目录、客户端目录和 `LauncherHub` 数据目录。
2. **连接地址与频道 ID 对齐**：
   - `ApiUrl`：填写 `LauncherHub` 的 HTTPS 源站地址；
   - `GameHost`：填写 `ServerS5A9` 宿主机可达 IPv4（与 `S5A9_SERVER_IP` 一致）；
   - `BootstrapPort`：默认 `23100`（与 `S5A9_CHANNEL_PORT` 一致）；
   - **`ChannelServerId`**：**必须与服务端 `Server/DfoServer/Resources/channel.txt` 中 `[server]` 段首行标识保持一致（默认值为 `2`）**；若服务端修改了频道表标识，须同步修改并重新打包。
3. **独立 HTTPS 注册（公网服推荐）**：
   - 在 `ServerS5A9` 关闭登录自动建号（`S5A9_AUTO_REGISTER=Off`），配置 `S5A9_REGISTRATION_PORT` 与 `S5A9_REGISTRATION_CERTIFICATE`（PKCS#12 `.pfx` 证书）开启 `POST /api/register`；
   - 在 `PurpleMagic` 登陆器配置 `RegistrationUrl`（`https://<host>:<port>/api/register`）；若使用自签证书，同步填入 `RegistrationCertificateSha256`。

---

## 二、GM 管理平台（推荐 `Cec1c/PurpleMagic`）

`PurpleMagic` 的 S5A9 管理链路为：

```text
浏览器 ──HTTPS──▶ GMService (catalogMode: "remote") ──HTTPS──▶ PlayerGateway (backend: "s5a9") ──▶ ServerS5A9 (/api/* + /api/admin/v1/*)
```

该架构下 **`PlayerGateway` 与 `GMService` 无需直连 S5A9 数据库，也无需重复挂载或索引本地 `Script.pvf`**，物品与任务词典均直接消费服务端实载的 95 PVF 数据。

### 第一步：在 `ServerS5A9` 开启纯 JSON 管理 API

- **Docker 部署（编辑 `.env` 后 `docker compose up -d`）**：
  ```dotenv
  S5A9_GM_WEB_PORT=23103
  S5A9_GM_TOKEN=<32-128位URL安全随机令牌>
  S5A9_FILE_LOGS=On
  ```
- **裸机启动（通过 `start-server.bat` / `start-server.sh`）**：
  ```bash
  export S5A9_GM_WEB_PORT=23103
  export S5A9_GM_TOKEN="<32-128位URL安全随机令牌>"
  # 启动脚本已默认传入 --file-logs On，确保 gm-audit.jsonl 实时记录审计
  ./start-server.sh
  ```
  > 若您不经脚本而直接调用 `dotnet DfoServer.dll`，请务必显式附带 `--gm-web-port 23103 --gm-token <token> --file-logs On`，否则 GM 审计不会落盘。

启动完成后，在本机查询元数据接口并记下 64 位小写十六进制 `pvfChecksum`（完整接口契约见 [docs/ADMIN_API_V1.md](ADMIN_API_V1.md)）：

```bash
curl -sS -H "X-GM-Token: <你的S5A9_GM_TOKEN>" http://127.0.0.1:23103/api/admin/v1/meta
```

确认返回 `contractVersion: "s5a9-admin-v1"`、`gameLine: "s5a9"`、`maxLevel: 95` 且 `pvfChecksum` 非空。

### 第二步：配置 `PurpleMagic` 的 `PlayerGateway` 与 `GMService`

完整参数与安全细节请参考上游文档：[Cec1c/PurpleMagic · `docs/GM_S5A9.md`](https://github.com/Cec1c/PurpleMagic/blob/main/docs/GM_S5A9.md)。

1. **`PlayerGateway` 配置片段**（将 `management.backend` 设为 `"s5a9"`，通过环境变量 `PURPLEMAGIC_S5A9_ADMIN_TOKEN` 或 `s5a9AdminToken` 注入上一步的 `S5A9_GM_TOKEN`）：
   ```json
   {
     "management": {
       "backend": "s5a9",
       "listen": "127.0.0.1:48080",
       "s5a9AdminUrl": "http://127.0.0.1:23103",
       "serviceToken": "<至少32位独立服务间令牌>",
       "pvfSha256": "<与/api/admin/v1/meta返回的pvfChecksum一致>"
     }
   }
   ```
2. **`GMService` 配置片段**（必须使用远端词典模式 `catalogMode: "remote"` 并配置 `sessionStorePath`）：
   ```json
   {
     "catalogMode": "remote",
     "listen": "127.0.0.1:48081",
     "publicOrigin": "https://gm.example.invalid",
     "loginKeySha256": "<控制台登录口令的SHA-256>",
     "sessionStorePath": "runtime/gm-sessions.json",
     "webRoot": "gm-console/dist",
     "gateway": {
       "url": "https://gateway.example.invalid",
       "token": "<与PlayerGateway相同的serviceToken>",
       "pvfSha256": "<与PlayerGateway相同的64位小写SHA-256>"
     }
   }
   ```

> [!NOTE]
> `PlayerGateway` 与 `GMService` 均会强校验 `pvfSha256` 与 `ServerS5A9` 启动时上报的 `pvfChecksum` 一致。日后更新 `Script.pvf` 后，请同步更新两端 `pvfSha256` 并重启管理服务。

### 第三步：已实测闭环的功能范围

| 控制台模块 | 已打通能力 |
| --- | --- |
| **仪表盘** | 账号总数、角色总数、在线角色、持久禁用账号、运行态封禁规则数及滚动 24 小时活跃/登录/通关指标 |
| **账号与角色** | 按账号/角色名/ID 搜索分页、展开账号下 95 级角色列表、读取角色实时摘要与基础资产 |
| **账号与安全运维（GM）** | 账号密码重置（带 `revision` 校验）、断开连接（踢下线）、小退到选角（支持账号级无角色名小退）、账号 / IP / CIDR 单目标运行态永久封禁与即时解封（无并发覆盖） |
| **95 PVF 物品与任务词典** | 直接检索真实 95 PVF 物品及属性详情；无角色依赖的全局 95 任务词典检索 |
| **单角色发放闭环（邮件 / 直发）** | 完整 `预览发放 -> 确认发送` 流程：支持**物品邮件**、**金币邮件**与**直接入包**；签名令牌绑定 `expectedCharacterId` 与 `pvfChecksum`，全链携带 `Idempotency-Key` 防重复发放并回读 `characterId` 回执 |
| **全服广播与系统公告** | 聊天/GM 喇叭/弹窗广播与系统公告下发 |
| **实时操作审计** | 查询并展示 `ServerS5A9` 落盘的 `gm-audit.jsonl` 最近操作审计记录 |

### 第四步：安全隔离建议

1. **严禁公网裸露 `23103`**：`ServerS5A9` 的 `--gm-web-port`（`23103`）仅应监听 `127.0.0.1` 或部署在私有内网 / VPN / SSH 隧道内；跨机通信必须走 HTTPS 反向代理或加密隧道。
2. **令牌分离与防泄露**：`S5A9_GM_TOKEN` 与 `PlayerGateway` ↔ `GMService` 的 `serviceToken` 必须分别独立随机生成（建议 ≥ 32 位），通过环境变量或受限权限配置文件注入，禁止提交进 Git 仓库。
3. **强制 HTTPS 浏览器入口**：`GMService` 的 `publicOrigin` 须为 `https://...` 并由反向代理终结 TLS，确保会话 Cookie 保持 `Secure` 属性与严格 `Origin` 校验。
4. **公网前自查**：其余账号与端口安全要求请一并核对 [SECURITY.md](../SECURITY.md)。
