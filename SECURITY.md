# 安全策略 / Security Policy

## 支持范围 / Supported Versions

目前仅对 `main` 分支最新源码及 **Docker + MariaDB** 主线部署提供安全修复与评估。旧版 SQLite 与已归档的 `archive/legacy-gmweb/` 不再提供安全维护。

## 漏洞报告渠道 / Reporting a Vulnerability

**请勿在公开 Issue 或 Pull Request 中披露未修复的高危安全漏洞**（如认证绕过、GM API 越权、SQL 注入、远程拒绝服务或凭据泄露）。

请通过 GitHub 仓库的 **Security Advisories（私密漏洞报告）** 提交细节：

- 入口：`https://github.com/Cec1c/ServerS5A9/security/advisories/new`
- 请包含：受影响模块与文件位置、触发前置条件、最小复现步骤或 PoC（使用 RFC 5737 测试地址与合成数据，勿附带真实玩家数据或线上凭据）以及潜在影响评估。

维护者会在确认复现与影响范围后尽快响应并协调修复发布。

## 公网部署安全基线（必读）

在任何面向公网或半公开局域网部署前，运营与运维人员**必须逐项核查以下 6 条安全基线**：

1. **处理默认开发账号与自动注册策略**
   - `Server/DfoServer/Game/Auth/LoginCredentials.cs` 与 `AuthenticationService.cs` 默认保留开发账号 `10000` 及其演示口令摘要，且 `VerifyOrCreateLogin` 支持未知账号首次登录自动创建。
   - 公网服设置 `S5A9_AUTO_REGISTER=Off`（或 `--auto-register Off`），禁止未知账号在游戏首次登录时自动建号。默认 `On` 保留原有行为；显式 CLI 优先于环境变量。
   - `Off` 保留已有账号登录与独立 HTTPS `POST /api/register`（`--registration-port` + `--registration-certificate`）显式注册。开发账号初始化仍会执行；公开运行前必须单独禁用/改密默认开发账号。
2. **隔离客户端内嵌网页与虚拟充值端口（`23104`）**
   - `--recharge-web-port` 取值必须为 `1..65535`（默认 `23104`），同时承载游戏内嵌客户端页面与虚拟点券/黑钻模拟页（不连接真实第三方支付）。
   - `docker-compose.yml` 默认仅将该端口绑定于宿主机 `127.0.0.1`；公网部署请保持本机隔离或置于受控反向代理/防火墙白名单之后，切勿直接对 `0.0.0.0` 暴露虚拟充值端点。
3. **严格保护 `/api/*` 管理接口（供 PurpleMagic 对接）**
   - 旧版内嵌 `/gm/*` 网页已剥离归档至 `archive/legacy-gmweb/`。`--gm-port`（仅本机）与 `--gm-web-port` 默认均为 `0`（关闭）。
   - 如需接入 **[Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)** 等外部管理工具，必须通过环境变量 `S5A9_GM_TOKEN` 配置高强度随机令牌（8–128 位 URL 安全字符），且保持 `docker-compose.yml` 仅绑定 `127.0.0.1`、经由 SSH 隧道 / VPN / HTTPS 反向代理访问。
   - `/api/admin/v1/*` 沿用现有管理鉴权；写请求的 `Idempotency-Key` 在鉴权后处理，仅提供当前进程、完成后 15 分钟内的去重。重启、跨实例或 TTL 到期后重试须核对资产/邮件状态；详细错误码与限制见 [管理 API v1 契约](docs/ADMIN_API_V1.md)。
4. **管理扩展模块密钥注入**
   - 啄木鸟 GM 复审密钥（`DFO_WOODPECKER_GM_KEY`，64 位十六进制）、名望令牌密钥（`DFO_FAME_TOKEN_SECRET`）与 HTTPS 注册证书口令（`S5A9_REGISTRATION_CERT_PASSWORD`）一律通过 `.env`（严禁提交 Git）或系统密钥文件注入。
5. **MariaDB 最小权限与内网隔离**
   - 复制 `.env.example` 为 `.env` 后必须第一时间替换 `MARIADB_PASSWORD` 与 `MARIADB_ROOT_PASSWORD` 占位符；初始化表结构完成后建议将 `S5A9_MARIADB_SCHEMA_CHECK` 切换为 `Strict`。
   - `docker-compose.yml` 默认仅在 Docker 内部桥接网络暴露 MariaDB `3306` 端口，切勿直接映射到公网。
6. **Rust UDP 边车控制面隔离**
   - 启用 `--profile sidecar` 时，默认经共享卷 Unix Domain Socket（`unix:///run/dnf95/party-relay.sock`）通信，不暴露控制面 TCP 端口；如在 Windows 调试使用 HTTP 控制面，仅允许绑定 `127.0.0.1`。
