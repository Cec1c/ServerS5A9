# S5A9 JSON 管理契约 v1

接口挂在 `--gm-web-port` 的现有管理边界中；默认关闭。远端请求使用 `X-GM-Token`，写请求还需 `X-GM-Request: 1` 和业务确认字段 `confirm: true`。本机来源沿用免令牌规则；Host、监听端口和 Origin 校验保持不变。所有旧 `/api/*` 路由及响应结构保留。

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
    "idempotency": true,
    "banMutate": true,
    "expectedCharacterId": true,
    "questCatalog": true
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

## 运行态封禁

版本化管理客户端复用 `GET /api/security/bans` 读取规范快照：

```json
{"ok":true,"data":{"revision":0,"updatedAtUtc":0,"accounts":[],"ips":[],"cidrs":[]}}
```

三类规则条目均为 `{target, reason, expiresAtUtc}`；读取时 `expiresAtUtc` 为 Unix 秒或 null，仅返回当前有效规则。`revision` 是名单的版本，新空守卫从 0 开始，每次接受写入在守卫锁内加 1（含相同内容写入）；CAS 拒绝及时间自然流逝导致过期不递增。快照文件保存版本，旧格式非空名单加载为 1、空名单为 0；沿用原有尽力持久化策略，写盘失败仍实时生效，跨重启的版本连续性取决于保存成功。

`POST /api/admin/v1/security/bans/mutate`：

```json
{
  "kind":"account",
  "target":"alpha",
  "action":"ban",
  "reason":"operator reason",
  "expiresAtUtc":"2027-01-01T00:00:00Z",
  "expectedRevision":0,
  "confirm":true
}
```

- `kind` 为 `account|ip|cidr`，`action` 为 `ban|unban`；两者区分大小写。必须 `confirm: true`。
- `target` 必填，最长 160 字符，不含控制字符。账号去首尾空白并转小写；IP 规范化（IPv4 映射地址转 IPv4）；CIDR 为 IPv4 `/8..32`，规范化为网络地址/前缀，等价 CIDR 对应同一目标。不允许封禁回环地址或 127/8 网段。
- `reason` 可省略，默认空字符串，最长 1000 字符且不含控制字符；`expiresAtUtc` 可省略或 null，表示永久；字符串格式为 `yyyy-MM-ddTHH:mm:ssZ` 或带 `±HH:mm` 偏移。不支持小数秒。过去时间生成不生效规则。解封忽略 reason/expiry 的业务值，但仍校验格式。
- `expectedRevision` 为可选非负 int64。传入时在同一锁内 CAS；冲突返回 `409 {"ok":false,"code":"ban_revision_conflict","error":"封禁版本已变化，请重新读取","currentRevision":<执行时最新版本>}`，不改名单。省略时单目标原子修改，可并发修改不同目标而不丢更新；同时提交同一版本的 CAS 只允许一次写入成功。
- 只修改指定目标，其余账号、IP、CIDR 完全保留。生效账号封禁在释放守卫锁后踢线。成功结构如下，计数包含已保存但过期的规则；`active` 指本目标规则在操作时是否生效，解封为 false，不代表该账号不受其他 IP/CIDR 规则限制。

```json
{"ok":true,"data":{"revision":1,"kind":"account","target":"alpha","action":"ban","changed":true,"active":true,"kicked":false,"kickedAccounts":[],"updatedAtUtc":1800000000,"accountBans":1,"ipBans":0,"cidrBans":0}}
```

旧 `POST /api/security/bans/sync` 保留 `accounts/ips/cidrs/confirm`，新增可选 `expectedRevision` 与 `preserveOmitted`（默认 false），同样返回冲突码，成功 `data` 增加 revision，保留 updatedAtUtc、accountBans、ipBans、cidrBans、kickedAccounts。

| sync 调用 | 省略或 null 的分类 | 显式 `[]` 的分类 |
| --- | --- | --- |
| preserveOmitted 未传或 false（无论是否提供 expectedRevision） | 清空，保持原全量替换行为 | 清空 |
| preserveOmitted=true（可与 CAS 同时使用） | 保留锁内当前分类 | 清空 |

Provider 单条操作使用 mutate，不用 GET 后拼接全量名单。若冲突后重新读取并修改请求，须使用新的 Idempotency-Key；用旧 Key 重试会重放原冲突响应。

## 固定角色身份发放

以下请求体均新增可选正 int32 `expectedCharacterId`（1..2147483647），省略时兼容原调用：

| 路由 | 成功 data 的原字段（另新增 characterId） |
| --- | --- |
| `POST /api/mail/item` | target=mail、name、mail、attachments |
| `POST /api/mail/set` | target=mail、name、set、mails、pieces、partial、error |
| `POST /api/mail/gold` | target=mail、name、mail、gold |
| `POST /api/direct/item` | target=inventory、name、rev、item、itemName、count 及装备选项 |
| `POST /api/direct/set` | target=inventory、name、rev、set、items |

例如金币邮件：

```json
{"account":"alpha","name":"HeroOne","gold":100,"text":"gift","confirm":true,"expectedCharacterId":101}
```

```json
{"ok":true,"data":{"target":"mail","name":"HeroOne","characterId":101,"mail":123,"gold":100}}
```

ID 必须与最终按账号/名字解析的角色相同。名称缺失、同账号名称交换、删除重建或收件人归属不符均返回：

```json
{"ok":false,"code":"character_identity_mismatch","error":"角色身份已变更，请重新预览确认"}
```

状态码为 **409**，该发放请求不产生邮件、道具或金币。直发在 AccountOwners 锁内最终规划前核对，继续走原库存 revision 校验、在线快照同步和 returnFirst 流程；邮件在投递事务中复核 ID/账号/名字，MariaDB 对收件人行持锁至事务结束。传固定 ID 的套装邮件即使拆成两封也在一个事务内提交或回滚；不传固定 ID 的旧套装请求保留 partial 回执，整个批次固定同一收件人。所有成功回执的 `characterId` 是实际生效的角色 ID。

Provider 必须从预览阶段保存 ID 并随写请求发送，409 后重新读取和确认目标。正 ID 并不绕过账号、在线状态、物品、金币上限或既有确认校验。

## 全局任务词典

`GET /api/admin/v1/quests?q=&category=&page=1&pageSize=50` 不要求角色或账号。直接搜索已装载的 PVF 任务声明，按 minLevel、id 升序；q 去首尾空白后匹配精确十进制任务 ID 或不区分大小写的名称子串。未声明名称时显示“任务 ID”。此目录不包含角色完成状态或可接取资格。

```json
{"items":[{"id":10,"name":"Example Quest","grade":"epic","category":"main","minLevel":1}],"total":1,"page":1,"pageSize":50,"catalogAvailable":true}
```

category 省略、空串或 `*` 表示全部；其余只允许 `main|side|normal|daily|repeat|achievement|title|other` 中的现有分类键。分页与搜索合法性同 accounts/characters，默认 pageSize 为 50，最大 100，越过末页为空。无任务目录时返回 200 和 `{items:[],total:0,page,pageSize,catalogAvailable:false}`。`questCatalog` 表示已装载任务目录，与响应的 catalogAvailable 一致。`banMutate` 按封禁守卫装配状态返回；`expectedCharacterId=true` 表示上述五个入口支持身份保护。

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

该入口不需要 PVF，执行真实 SQLite HTTP/存储、HTTPS 注册，以及并发/失败路径测试。CI 还提供独立的 MariaDB 10.11 服务并通过 `S5A9_ADMIN_TEST_MARIADB` 运行同组 HTTP、分页、统计、封禁 CAS、固定 ID 失败路径与邮件事务测试。合成任务词典与最终 owner 库存边界也接入此入口；实际 PVF 下的发放仍由资源自测覆盖。手工设置该变量时必须使用空的 `s5a9_admin_test_*` 测试数据库；测试会建表并写入合成数据，不清空或删除数据库。
