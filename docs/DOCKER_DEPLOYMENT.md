# Docker + MariaDB 部署指南

**Docker Compose + MariaDB 10.11+** 是 `ServerS5A9` 的默认推荐部署方式与后续唯一持续维护的运行主线。

> [!IMPORTANT]
> 本仓库不携带客户端可执行文件、`Script.pvf` 或 `DisplayCompat.world.json`。启动容器前请先准备与客户端版本匹配的 `Script.pvf`。

## 1. 环境准备

- Docker Engine 24+ 与 Docker Compose v2（`docker compose version`）
- 与客户端匹配的 `Script.pvf`（建议记录其 SHA-256 便于团队核对）
- 可选：`DisplayCompat.world.json`（未提供时服务端自动使用空几何覆盖）

## 2. 放置资源与初始化环境变量

在仓库根目录执行：

```bash
mkdir -p runtime/resources runtime/data runtime/logs
# 将匹配版本的 Script.pvf 放入 runtime/resources/
cp /path/to/Script.pvf runtime/resources/Script.pvf
# 如需自定义几何显示覆盖，一并放入：
# cp /path/to/DisplayCompat.world.json runtime/resources/DisplayCompat.world.json

# Linux 宿主机如遇到挂载目录权限不足，可将 data/logs 授权给容器内置非 root 用户 app (UID 1654)：
# sudo chown -R 1654:1654 runtime/data runtime/logs

cp .env.example .env
```

编辑 `.env`，至少修改以下必选项：

| 变量 | 说明 | 示例 / 建议 |
| --- | --- | --- |
| `MARIADB_PASSWORD` | 业务库账号密码 | 替换为高强度随机密码（切勿保留 `change_me`） |
| `MARIADB_ROOT_PASSWORD` | MariaDB root 密码 | 替换为高强度随机密码 |
| `S5A9_SERVER_IP` | 客户端连接使用的服务端 IPv4 | 本机单人用 `127.0.0.1`；局域网/多人服务器改为宿主机可达 IPv4 |
| `S5A9_PUBLIC_ADDRESS` | UDP 组队中转对外宣称 IPv4 | 公网/NAT 场景填写公网 IPv4；留空则沿用 `S5A9_SERVER_IP` |
| `S5A9_AUTO_REGISTER` | 未知账号在游戏首次登录时自动建号 | 默认 `On`；公网服设为 `Off`，通过 HTTPS 注册或受保护的管理 API 显式建号 |

## 3. 一键启动与状态核验

```bash
# 构建镜像并后台拉起 MariaDB 10.11 + ServerS5A9
docker compose up -d --build

# 查看容器健康状态与启动日志
docker compose ps
docker compose logs -f servers5a9
```

首次启动时 `S5A9_MARIADB_SCHEMA_CHECK=AutoInit` 会自动在 MariaDB 中初始化全部 `292` 张业务表与触发器（`SaveVersion = 225`）。确认运行正常后，建议在 `.env` 中将 `S5A9_MARIADB_SCHEMA_CHECK` 改为 `Strict` 防止后续误用版本不匹配的数据库。

## 4. 启用高并发 Rust UDP 中转边车（可选）

多人团本高峰场景可将组队 UDP 转发卸载至零 GC 的 Rust 边车（`dnf95-party-relay`）：

1. 在 `.env` 中修改：
   ```dotenv
   S5A9_PARTY_RELAY_MODE=Sidecar
   S5A9_PARTY_RELAY_BASE_PORT=30200
   S5A9_PARTY_RELAY_POOL=128
   ```
2. 使用 `sidecar` profile 启动：
   ```bash
   docker compose --profile sidecar up -d
   ```

`party-relay` 容器与 `servers5a9` 通过共享卷 `relay_sock`（`unix:///run/dnf95/party-relay.sock`）通信，不向外部暴露任何控制面 TCP 端口。

## 5. 对接推荐管理工具 PurpleMagic

旧版内嵌 GM 管理网页（`/gm/*`）已从服务端剥离并归档至 `archive/legacy-gmweb/`。推荐使用 **[Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)** 作为 GM 管理平台与玩家登录器：

1. 在 `.env` 中开启受令牌保护的 `/api/*` 管理接口：
   ```dotenv
   S5A9_GM_WEB_PORT=23103
   S5A9_GM_TOKEN=<至少 8-128 位 URL 安全随机令牌>
   ```
2. `docker-compose.yml` 默认仅将 `23103` 绑定在宿主机 `127.0.0.1`，远端访问请走 SSH 隧道、VPN 或 HTTPS 反向代理，切勿直接将明文 HTTP 管理端口暴露在公网。

版本化接口为 `/api/admin/v1/meta`、`/api/admin/v1/dashboard`、`/api/admin/v1/accounts` 和 `/api/admin/v1/characters`；现有管理写路由支持 `Idempotency-Key`。字段、分页和重试语义见 [管理 API v1 契约](ADMIN_API_V1.md)。

`S5A9_AUTO_REGISTER=Off` 在重建服务容器后生效，已有账号登录和显式注册保持可用。独立 HTTPS 注册使用 `S5A9_REGISTRATION_PORT`、`S5A9_REGISTRATION_CERTIFICATE` 和可选证书密码；启用时需通过 Compose 覆盖文件把这些环境变量传入容器，挂载 PKCS#12 证书并显式映射注册端口。基础 Compose 未开放该端口。CLI 的 `--auto-register On|Off` 优先于环境变量；开发账号初始化独立于此开关，需按 [安全策略](../SECURITY.md) 单独处理。

## 6. 宿主机防火墙放行端口参考

| 端口 / 协议 | 用途 | 暴露建议 |
| --- | --- | --- |
| `23100/tcp` | 频道服务器 | 面向玩家开放 |
| `23101/tcp` | 主游戏服务端口 | 面向玩家开放 |
| `23106/tcp` | Native 独立传输端口 | 面向玩家开放 |
| `23300–23359/tcp` | 频道分类入口（42 个连续端口） | 面向玩家开放 |
| `30000–30063/udp` | 内置模式组队 UDP 中转池 | 面向玩家开放 |
| `30200–30327/udp` | Rust Sidecar 模式 UDP 中转池（仅启用 `--profile sidecar`） | 面向玩家开放 |
| `23104/tcp` | 游戏内嵌客户端页与虚拟点券模拟页 | **默认仅绑 `127.0.0.1`**，公网部署请保持隔离或按需经反向代理受控开放 |
| `23103/tcp` | GM HTTP API（`/api/*`，供 PurpleMagic 对接） | **默认关闭且仅绑 `127.0.0.1`**，必须配强 `S5A9_GM_TOKEN` 与加密隧道 |
| `3306/tcp` | MariaDB 数据库 | **仅 Docker 内部网络可达**，禁止对公网映射 |

## 7. MariaDB 备份与恢复

```bash
# 逻辑热备（一致性快照）
docker compose exec -T mariadb sh -c 'exec mariadb-dump --single-transaction --routines --triggers -u"$MARIADB_USER" -p"$MARIADB_PASSWORD" "$MARIADB_DATABASE"' > backup-$(date +%Y%m%d-%H%M%S).sql

# 从备份恢复（请先停止 servers5a9 容器）
docker compose stop servers5a9
docker compose exec -T mariadb sh -c 'exec mariadb -u"$MARIADB_USER" -p"$MARIADB_PASSWORD" "$MARIADB_DATABASE"' < backup-YYYYMMDD-HHMMSS.sql
docker compose start servers5a9
```

---

## 附录：旧版 SQLite（已停止维护，仅历史迁移留档）

> [!WARNING]
> **SQLite 后端已降级为历史边缘留档，后续更新不再对 SQLite 提供兼容性维护或新特性支持。** 多人及日常部署请直接使用上方 Docker + MariaDB 方案。

如您手头仍有历史 `SaveVersion = 225` 的 SQLite `game.db` 存档，可使用 `Tools/DbMigrate/migrate_sqlite_to_mariadb.py`（只读打开源库，不会修改原 `game.db`）将其一次性无损迁移至 MariaDB 并执行三层强校验（全表行数 + 核心资产聚合 + 非空表逐行 SHA-256）：

```bash
pip install pymysql
python Tools/DbMigrate/migrate_sqlite_to_mariadb.py \
  --sqlite /path/to/game.db \
  --host 127.0.0.1 --port 3306 \
  --user dnf95 --password <DB_PASSWORD> --database dnf95 \
  --init-schema --schema Server/DfoServer/Sqlite/mariadb_schema.sql
```
