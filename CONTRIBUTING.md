# 参与 ServerS5A9 贡献

欢迎向 **ServerS5A9**（DNF 95 C# / .NET 10 + Rust + Docker/MariaDB 服务端）提交缺陷报告、协议修复、回归测试与文档改进。中文或 English 均可。

[AGENTS.md](AGENTS.md) 汇总了仓库的架构边界、验证命令和公开提交要求。

## 1. 提交可复现的问题

请在 [Issues](https://github.com/Cec1c/ServerS5A9/issues/new/choose) 选择对应模板：

- 注明客户端与 PVF 版本（建议附 `Script.pvf` SHA-256）、部署方式（Docker / 源码）、出错模块、预期行为、实际行为、复现步骤与人数。
- 涉及组队、UDP 中转、跨频道或团本（魔界大战 / 普雷·伊希斯 / 超时空漩涡 / 卢克 / 安徒恩）时，请补充队长与队员视角、角色阶段及事件先后顺序。
- **公开可见提醒**：提交日志、报错或抓包片段前，务必移除账号、密码、公网 IP、管理令牌、数据库连接串等私密信息。
- **范围说明**：旧版 SQLite 后端与已归档的 `archive/legacy-gmweb/` 不再接受功能维护；GM 界面与登录器相关需求请前往 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)。

## 2. 分支命名与提交规范

从最新 `main` 拉取代码并创建语义清晰的分支：

- `fix/<topic>`：缺陷修复与协议兼容修复（如 `fix/prey-creator-slot`、`fix/fiendwar-return`）
- `feat/<topic>`：新玩法、工具或 Docker/协议能力扩展
- `perf/<topic>`：性能、MariaDB SQL 或 Rust 边车优化
- `docs/<topic>`：文档、模板与说明维护

提交信息建议使用 Conventional Commits 风格。每个 PR 尽量聚焦单一问题，并在 PR 模板中说明触发条件、改动范围、MariaDB 迁移影响及实测结果。

每个 PR 至少新增一份 [变更记录](changelog.d/README.md)，填写 `changelog.d/YYYYMMDD-<slug>.<type>.md` 的路径、变更内容和验证结果。已合并的片段保持不变。

## 3. 本地构建与验证命令

在仓库根目录执行以下检查（构建不需要 `Script.pvf` 或现有数据库）：

### .NET 10 服务端与工具

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-admin
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-registration
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json
```

管理接口自测通过 `S5A9_ADMIN_TEST_MARIADB` 连接专用的 `s5a9_admin_test_*` 测试库。未配置时，MariaDB 集成项会显示 `SKIP`。请单独记录该项结果。

需要复现无 PVF 核心自测时，运行 `dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-core`。2026-12-19 的诊断发现 25 项失败，常规运行会在首个错误处停止。该套件暂未纳入 CI 必过项，详见 [已知问题](docs/KNOWN_ISSUES.md)。

持有匹配 `Script.pvf` 时，可按改动范围运行定向 TCP 回归组（运行参数必须放在测试命令之前，所有路径优先传绝对路径）：

```bash
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll \
  --pvf-path /path/to/Script.pvf \
  --selftest-tcp fiendwar-board-rules,fiendwar-recovery
```

### Rust UDP 中转边车与 Docker 镜像校验

```bash
cargo check --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
docker compose --env-file .env.example config --quiet
docker compose --env-file .env.example --profile sidecar config --quiet
```

### Python 迁移工具与公开仓库卫生守卫

```bash
python -m py_compile Tools/DbMigrate/*.py scripts/*.py
python scripts/check_public_hygiene.py
python -m unittest discover -s scripts -p "test_*.py" -v
python scripts/check_changelog_fragments.py --base origin/main
git diff --check
git diff --cached --check
```

先暂存新增片段。使用 Fork 时，基线应指向最新的上游 `main`。上面的通配符命令适用于 Bash。

### GitHub Actions 的检查范围

每个 PR 都运行路径分流、公开内容检查和片段校验。纯文档改动可跳过构建，未知代码路径会触发全部构建。`ci-required` 检查所有必跑任务和按路径选中的任务。推送到 `main` 和手动触发时运行全部构建，同时检查已有片段格式。

首次通过外部 Fork 提交 PR 时，GitHub Actions 可能显示 `action_required`。这表示运行正等待维护者检查改动并点击 **Approve and run**，批准后才会开始执行。

## 4. 提交 PR 前的强制自检

- **编译与分层守卫**：`DfoServer.csproj` 开启了 `Nullable=enable` 与 `TreatWarningsAsErrors=true`，且构建会自动运行 `Tools/ArchitectureCheck` Roslyn 分层分析器；不得绕过警告或破坏分层依赖。
- **协议与 MariaDB 主线**：
  - 修复协议行为时，检查封包顺序、队长/队员双视角以及退出/断线分支；
  - 涉及数据库 Schema 或 SQL 改动时，优先保证 **MariaDB 10.11+ 主线**（`Sqlite/mariadb_schema.sql`、`Persistence/MariaDb*.cs`）的正确性与迁移路径。
- **公开发布脱敏零泄露**：
  - 严禁提交 `.env`、`.pvf`、`.npk`、`.db`、`.sqlite`、`.pfx`、`.pem`、`.key`、`.pcap`、日志或构建输出目录；
  - 测试与注释中如需示例 IPv4，一律使用 RFC 5737 文档网段（`192.0.2.0/24`、`198.51.100.0/24`、`203.0.113.0/24`）或回环地址，禁止写入真实公网 IP 与个人本机盘符路径；
  - 保留原有许可证头与第三方版权声明（见 [LICENSE](LICENSE) 与 [THIRD-PARTY.md](THIRD-PARTY.md)）。
- **验证如实填写**：区分 `PASS` / `FAIL` / `SKIP` / 未执行，不虚构未在当前环境跑过的测试结论。
