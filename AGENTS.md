# ServerS5A9 贡献指南

## 代码边界

- 服务端使用 .NET 10。保持 `Nullable=enable` 和 `TreatWarningsAsErrors=true`，遵守 `Tools/ArchitectureCheck` 的 Roslyn 分层检查。
- 主存储为 MariaDB 10.11+。改动持久化时，核对建表脚本、旧库迁移、事务和角色数据生命周期。
- Rust 组队中转边车位于 `Tools/PartyRelaySidecar/`。涉及协议时，同时核对服务端与边车的包格式、时序和断线处理。
- 旧版 SQLite 后端和 `archive/legacy-gmweb/` 仅供兼容性参考，不新增功能。登录器与 GM 界面由 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic) 维护。

## 提交与验证

从最新 `main` 建分支。每个 PR 至少新增一份 [变更记录](changelog.d/README.md)，路径为
`changelog.d/YYYYMMDD-<slug>.<type>.md`。保留历史片段，纠错时新增片段。

在仓库根目录运行以下检查。先暂存新片段，再按基线校验。管理接口集成测试只连接独立的
`s5a9_admin_test_*` 测试库，通过环境变量 `S5A9_ADMIN_TEST_MARIADB` 提供连接串。

```sh
dotnet build ServerS5A9.slnx -c Release
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-admin
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-registration
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
python scripts/check_public_hygiene.py
python -m unittest discover -s scripts -p "test_*.py" -v
python scripts/check_changelog_fragments.py --base origin/main
git diff --check
git diff --cached --check
```

- 在 PR 中逐项写明 `PASS`、`FAIL`、`SKIP` 或未执行，以及缺失的资源或环境。见 [验证记录](docs/VALIDATION.md)。
- 公开代码、提交信息、日志和截图都要脱敏。禁止提交私钥、令牌、口令、个人邮箱、本机盘符路径、真实公网 IP、游戏档案、存档和抓包。示例公网地址只用 RFC 5737 文档网段。
- 更多验证方法和提交流程见 [CONTRIBUTING.md](CONTRIBUTING.md)。
