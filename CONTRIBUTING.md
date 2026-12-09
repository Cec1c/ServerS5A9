# 参与 ServerS5A9 贡献

欢迎向 **ServerS5A9**（DNF 95 C# / .NET 10 + Rust 服务端）提交缺陷报告、协议修复、回归测试与文档改进。中文或 English 均可。

> 如反馈 DNF 90（Go 服务端）相关问题，请前往姊妹仓库 [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3)。

## 1. 提交可复现的问题

请在 [Issues](https://github.com/Cec1c/ServerS5A9/issues/new/choose) 选择对应模板：

- 注明客户端与 PVF 版本（建议附 `Script.pvf` SHA-256）、出错模块、预期行为、实际行为、复现步骤与人数。
- 涉及组队、UDP 中转、跨频道或团本（安徒恩 / 卢克 / 超时空漩涡 / 普雷·伊希斯）时，请补充队长与队员视角、角色阶段及事件先后顺序。
- **公开可见提醒**：提交日志、报错或抓包片段前，务必移除账号、密码、公网 IP、管理令牌、数据库连接串等私密信息。

## 2. 分支命名与提交规范

从最新 `main` 拉取代码并创建语义清晰的分支：

- `fix/<topic>`：缺陷修复与协议兼容修复（如 `fix/prey-creator-slot`、`fix/fiendwar-return`）
- `feat/<topic>`：新玩法、工具或协议能力扩展
- `perf/<topic>`：性能、MariaDB SQL 或 Rust 边车优化
- `docs/<topic>`：文档、模板与说明维护

提交信息建议使用 Conventional Commits 风格（如 `fix(raid): preserve creator squad slot in Prey normal lobby`、`perf(sidecar): reduce UDP relay allocation on hot path`）。每个 PR 尽量聚焦单一问题，并在 PR 模板中说明触发条件、改动范围、持久化迁移影响及实测结果。

## 3. 本地构建与验证命令

在仓库根目录执行以下检查（构建不需要 `Script.pvf` 或现有数据库）：

### .NET 10 服务端与工具

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json
```

无 PVF 基础核心自测（注意对照 [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) 与 [docs/VALIDATION.md](docs/VALIDATION.md) 记录首个错误与 `SKIP`，切勿将 `SKIP` 报告为通过）：

```bash
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-core
```

持有匹配 `Script.pvf` 时，可按改动范围运行定向 TCP 回归组（运行参数必须放在测试命令之前，所有路径优先传绝对路径）：

```bash
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll \
  --pvf-path /path/to/Script.pvf \
  --selftest-tcp fiendwar-board-rules,fiendwar-recovery
```

### Rust UDP 中转边车

```bash
cargo check --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
```

### Python 迁移工具与公开仓库卫生守卫

```bash
python -m py_compile Tools/DbMigrate/generate_mariadb_schema.py Tools/DbMigrate/migrate_sqlite_to_mariadb.py scripts/check_public_hygiene.py
python scripts/check_public_hygiene.py
git diff --check
```

## 4. 提交 PR 前的强制自检

- **编译与分层守卫**：`DfoServer.csproj` 开启了 `Nullable=enable` 与 `TreatWarningsAsErrors=true`，且构建会自动运行 `Tools/ArchitectureCheck` Roslyn 分层分析器；不得绕过警告或破坏分层依赖。
- **协议与持久化边界**：
  - 修复协议行为时，检查封包顺序、队长/队员双视角以及退出/断线分支；
  - 涉及数据库 Schema 或 SQL 改动时，同时评估 SQLite 与 MariaDB 10.11+ 兼容性（`Sqlite/game_schema.sql`、`Sqlite/mariadb_schema.sql`、`Persistence/MariaDbSqlTranslator.cs`），并说明旧库迁移与回滚方案。
- **公开发布脱敏零泄露**：
  - 严禁提交任何 `.pvf`、`.npk`、`.db`、`.sqlite`、`.env`、`.pfx`、`.pem`、`.key`、`.pcap`、日志或构建输出目录；
  - 测试与注释中如需示例 IPv4，一律使用 RFC 5737 文档网段（`192.0.2.0/24`、`198.51.100.0/24`、`203.0.113.0/24`）或回环地址，禁止写入真实公网 IP 与个人本机盘符路径；
  - 保留原有许可证头与第三方版权声明（见 [LICENSE](LICENSE) 与 [THIRD-PARTY.md](THIRD-PARTY.md)）。
- **验证如实填写**：区分 `PASS` / `FAIL` / `SKIP` / 未执行，不虚构未在当前环境跑过的测试结论。
