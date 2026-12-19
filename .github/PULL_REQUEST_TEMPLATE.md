## 修改与原因 / What and why

<!-- 简述问题场景、根因与修改后的行为；关联 Issue 可写 Closes #123。 -->

## 影响范围与依赖 / Scope and dependencies

- 涉及模块（如 `Server/DfoServer/Game`、`Persistence`、`Tools/PartyRelaySidecar` 等）：
- 是否涉及数据库 Schema / 迁移（SQLite 与 MariaDB 10.11+ 兼容性）：
- 是否依赖特定客户端版本、PVF 或外部配置：

## 变更记录 / Change note

<!-- 填写新增的 changelog.d/YYYYMMDD-<slug>.<type>.md 路径，保留历史片段。 -->

## 验证记录 / Validation

<!-- 如实填写实际执行过的命令与状态（PASS / FAIL / SKIP / 未执行）；不可将 SKIP 或仅编译写成全量通过。 -->

| 命令或场景 | 结果 | 备注 |
| --- | --- | --- |
| `dotnet build ServerS5A9.slnx -c Release` | | |
| `dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build` | | |
| `--selftest-admin` | | 单独注明 MariaDB 集成结果 |
| `--selftest-registration` | | |
| `cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked` | | |
| `docker compose --env-file .env.example config --quiet` / `docker build` | | |
| `python scripts/check_public_hygiene.py` | | |
| `python -m unittest discover -s scripts -p "test_*.py" -v` | | |
| `python scripts/check_changelog_fragments.py --base origin/main` | | |
| 专项回归 / `--selftest-tcp` | | |

## 提交前自检 / Checklist

- [ ] 改动聚焦，未破坏 `Nullable=enable`、`TreatWarningsAsErrors=true` 与 `ArchitectureCheck` 分层约束。
- [ ] 如改动协议或团本，已核对封包顺序、队长/队员视角及断线/退出分支。
- [ ] 如改动持久化，已同时评估 SQLite 与 MariaDB 兼容性。
- [ ] 已运行 `python scripts/check_public_hygiene.py`，不含真实公网 IP、个人盘符路径、私钥/令牌、玩家存档或 `.pvf`/`.db` 文件。
- [ ] 保留原有许可证头与 `THIRD-PARTY.md` 声明，相关文档已同步更新。
