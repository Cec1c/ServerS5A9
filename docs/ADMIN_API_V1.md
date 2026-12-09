# S5A9 JSON 管理契约 v1

接口挂在 `--gm-web-port` 的现有管理边界中；默认关闭。远端请求使用 `X-GM-Token`，写请求还需 `X-GM-Request: 1` 和原有业务 `confirm: true`。本机来源沿用免令牌规则；Host、监听端口和 Origin 校验保持不变。所有旧 `/api/*` 路由及响应结构保留。

## 元数据

`GET /api/admin/v1/meta` 返回顶层 JSON，无 `data` 包装。正常完整装配的示例：

```json
{
  "contractVersion": "s5a9-admin-v1",
  "gameLine": "s5a9",
  "maxLevel": 95,
  "storageProvider": "MariaDb",
  "partyRelayMode": "InProcess",
  "autoRegister": true,
  "pvfChecksum": "<64 lowercase SHA-256 hex characters>",
  "capabilities": {
    "dashboard": true,
    "accounts": true,
    "characters": true,
    "mail": true,
    "inventory": true,
    "progression": true,
    "contracts": true,
    "quotas": true,
    "broadcast": true,
    "catalog": true,
    "idempotency": true
  }
}
```

`storageProvider` 为 `MariaDb` 或 `Sqlite`，`partyRelayMode` 为 `InProcess` 或 `Sidecar`。`pvfChecksum` 在启动时从**已打开的 PVF 归档**计算一次；未装配 PVF 摘要时为空串。契约、额度、广播和物品库能力根据实际装配返回布尔值。中转模式表示配置，运行状态见 dashboard。

## 运营概览

`GET /api/admin/v1/dashboard`：

```json
{
  "observedAt": "2026-01-01T08:01:00+08:00",
  "startedAt": "2026-01-01T00:00:00+00:00",
  "uptimeSeconds": 60,
  "online": 0,
  "totalAccounts": 3,
  "totalCharacters": 3,
  "disabledAccounts": 1,
  "runtimeBannedAccounts": 0,
  "storageProvider": "MariaDb",
  "partyRelay": {
    "enabled": true,
    "mode": "InProcess",
    "initialized": true,
    "boundPorts": 64,
    "poolSize": 64
  },
  "recent24Hours": {
    "successfulLogins": 2,
    "failedLogins": 1,
    "activeAccounts": 1,
    "dungeonClears": 1,
    "activeCharacters": 1
  }
}
```

`online` 沿用现有在线角色目录计数；`disabledAccounts` 为持久凭据中禁用的账号数，`runtimeBannedAccounts` 为未过期的运行时账号封禁规则数（可能与禁用账号重合，也可能包含尚未注册的账号，不能相加作为唯一被封账号数）。IP/CIDR 封禁不计入账号数。

24 小时窗口为 `[observedAt - 24h, observedAt]`，`activeAccounts` 为成功登录的去重账号数，`activeCharacters` 为通关记录的去重角色数。各项为只读运营统计，繁忙时可能观察到不同提交时刻。`initialized` 表示中转实例已装配；`boundPorts` 是实例报告的绑定数，不表示所有远端网络链路健康。

## 分页与搜索

| 接口 | 查询参数 |
| --- | --- |
| `/api/admin/v1/accounts` | `q` 搜索账号 ID / 用户名；`disabled=true` 或 `false` 筛选持久账号封禁状态；`page`、`pageSize` |
| `/api/admin/v1/characters` | `q` 搜索角色 ID / 角色名 / 账号 ID；`accountId` 精确筛选所属账号；`page`、`pageSize` |

默认 `page=1&pageSize=20`；`page >= 1`，`pageSize` 为 `1..100`。非法数值、超范围值或超过 160 字符/含控制字符的搜索条件返回 400。越过末页返回空 `items`，保留匹配的 `total`。排序分别为账号 ID 和角色 ID 升序。搜索按子串匹配，`%`、`_`、`!` 视为普通字符，不作为通配符。

S5A9 的账号主键是字符串登录名，`accountId` 与 `username` 相同；没有独立的数字账号 ID。查询不读取密码、盐或摘要。

```json
{
  "items": [{ "accountId": "alpha", "username": "alpha", "disabled": false, "revision": 1, "characters": 2 }],
  "total": 1,
  "page": 1,
  "pageSize": 20
}
```

```json
{
  "items": [{ "id": 101, "accountId": "alpha", "slot": 0, "name": "HeroOne", "job": 0, "growType": 0, "level": 1, "gold": 0, "revision": 0 }],
  "total": 1,
  "page": 1,
  "pageSize": 20
}
```

## 管理写请求重试

现有管理 POST、PUT、PATCH、DELETE 支持可选 `Idempotency-Key`，无需迁移写路由。未传头时保持原执行行为。Key 必须为 1–128 个可打印 ASCII 字符，且只能传一个头值。

- 在每次管理鉴权及来源校验通过后，以 `Method + Path + Key` 查找记录。请求体按原始字节计算 SHA-256；相同 JSON 的不同空格也属于不同请求体。查询串或 Content-Type 改变同样视为冲突。
- 同 Key、相同请求重放原状态码、Content-Type 和响应字节，并返回 `X-Idempotency-Replayed: true`。邮件投递、在线小退、资产修改和审计不会再次执行。
- 请求内容冲突返回 `409 idempotency_conflict`；仍在执行返回 `409 idempotency_in_progress`。非法 Key 返回 `400 invalid_idempotency_key`。
- 每个管理监听实例最多保留 2048 条记录。完成后的 TTL 为 15 分钟；进行中的记录永不因 TTL 或容量被淘汰。缓存对进行中的响应预留空间，总响应预算为 64 MiB；容量不足时在业务执行前返回 `503 idempotency_capacity`，可稍后以同 Key 重试。
- 带 Key 的请求体上限为 128 KiB（超出返回 413），响应缓冲上限为 1 MiB。执行期间出现异常、取消或响应超限时，缓存 `500 idempotency_outcome_unknown`，防止已提交的副作用被再次执行。客户端断开后仍完成结果记录；随后可用同 Key 读取结果。
- `idempotency_outcome_unknown` 应先通过邮件、资产和审计查询核实结果，再决定后续操作。缓存仅存于当前进程；重启、跨实例请求及 TTL 到期后不提供重复执行保护。Provider 应复用 Key 和完全相同的请求内容，并在这些边界后核对业务状态。

玩家充值、几何查询、邀请、名望及啄木鸟独立会话接口保持各自的鉴权与重试合同；不进入这个管理缓存。

## 自动注册与验证入口

`--auto-register On|Off` 对应 `S5A9_AUTO_REGISTER`，默认 `On`，显式 CLI 参数优先。`Off` 仅禁止未知账号通过游戏首次登录建号；认证返回现有 `InvalidCredentials` 失败路径，不插入账号。已有账号、独立 HTTPS `POST /api/register` 和管理端显式注册保持可用。启动时的开发账号初始化仍遵循原规则，公网部署须单独处理其口令和启停状态。

```bash
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-admin
```

该入口不需要 PVF，执行真实 SQLite HTTP/存储、HTTPS 注册，以及并发/失败路径测试。CI 还提供独立的 MariaDB 10.11 服务并通过 `S5A9_ADMIN_TEST_MARIADB` 运行同组 HTTP、分页、统计和邮件测试。手工设置该变量时必须使用空的 `s5a9_admin_test_*` 测试数据库；测试会建表并写入合成数据，不清空或删除数据库。
