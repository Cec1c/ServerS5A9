# 安全策略 / Security Policy

## 支持范围 / Supported Versions

目前仅对 `main` 分支最新源码提供安全修复与评估。历史离线快照不再单独回溯维护。

## 漏洞报告渠道 / Reporting a Vulnerability

**请勿在公开 Issue 或 Pull Request 中披露未修复的高危安全漏洞**（如认证绕过、GM 越权、SQL 注入、远程拒绝服务或凭据泄露）。

请通过 GitHub 仓库的 **Security Advisories（私密漏洞报告）** 提交细节：

- 入口：`https://github.com/Cec1c/ServerS5A9/security/advisories/new`
- 请包含：受影响模块与文件位置、触发前置条件、最小复现步骤或 PoC（使用 RFC 5737 测试地址与合成数据，勿附带真实玩家数据或线上凭据）以及潜在影响评估。

维护者会在确认复现与影响范围后尽快响应并协调修复发布。

## 公网部署安全基线（必读）

本仓库默认配置面向**本地开发与隔离测试**，在任何面向公网或半公开局域网部署前，运营与运维人员**必须逐项核查以下 6 条安全基线**：

1. **处理默认开发账号与自动注册策略**
   - `Server/DfoServer/Game/Auth/LoginCredentials.cs` 与 `AuthenticationService.cs` 默认保留开发账号 `10000` 及其演示口令摘要，且 `VerifyOrCreateLogin` 支持未知账号首次登录自动创建。
   - 公开运行前必须评估并禁用/改密默认开发账号，并根据运营策略决定是否收紧登录自动建号或改用独立 HTTPS 注册通道（`--registration-port` + `--registration-certificate`）。
2. **隔离或关闭默认虚拟充值端口（`23104`）**
   - `--recharge-web-port` 默认为 `23104`，提供游戏内虚拟点券与黑钻票据充值模拟页（不连接真实第三方支付）。
   - 如不希望玩家自助发放虚拟点券/黑钻，公网部署时请显式传 `--recharge-web-port 0` 或在防火墙层禁止外部访问该端口。
3. **严格保护 GM 管理入口**
   - `--gm-port`（仅绑定 `127.0.0.1`）与 `--gm-web-port` 默认均为 `0`（关闭）。
   - 如需开启远程 GM 网页，必须通过 `--gm-token` 或环境变量 `S5A9_GM_TOKEN` 配置高强度随机令牌，并置于 HTTPS 反向代理及内网/VPN/IP 白名单之后；切勿直接明文暴露在公网 HTTP 上。
4. **管理扩展模块密钥注入**
   - 啄木鸟 GM 复审密钥（`DFO_WOODPECKER_GM_KEY`，64 位十六进制）、名望令牌密钥（`DFO_FAME_TOKEN_SECRET`）与 HTTPS 注册证书口令（`S5A9_REGISTRATION_CERT_PASSWORD`）一律通过环境变量或受保护的系统密钥文件注入，严禁写入源码或提交到 Git。
5. **MariaDB 最小权限与网络隔离**
   - 启用 `--storage-provider MariaDb` 时，为服务端创建仅限目标业务库最小权限（`SELECT, INSERT, UPDATE, DELETE`，初始化后可收紧 DDL）的独立账号，连接串经 `S5A9_MARIADB_CONNECTION` 注入，且 MariaDB 端口仅监听内网或回环地址。
6. **Rust UDP 边车控制面隔离**
   - 使用 `--party-relay-mode Sidecar` 时，Linux 优先使用权限受控的 Unix Domain Socket（如 `unix:///run/dnf95/party-relay.sock`）；Windows 使用 HTTP 控制面时仅允许绑定 `127.0.0.1`，禁止将控制面端口暴露给公网。
