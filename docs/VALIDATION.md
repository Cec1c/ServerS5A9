# 验证记录与现状说明

## 无 PVF 诊断（2026-12-19）

诊断基线为 `c2ddae6`。Windows 使用 .NET SDK 10.0.401，Linux 使用 .NET 10 SDK 容器。两端均未加载游戏资源。

| 检查 | 结果 | 范围 |
| --- | --- | --- |
| `--selftest-registration` | **PASS，28/28** | Windows 与 Linux 均通过，已纳入 .NET CI |
| `PreyTeamProtocolTests` | **PASS** | `main` 已修正普通普雷创建者的位置断言，旧版第 117 行失败仅见下方历史记录 |
| `--selftest-core` 常规执行 | **FAIL** | 两端均在 `CharacterRepository.Deletion.cs:116` 读取 `"Wedding": null` 时停止 |
| `RunCoreAsync` 隔离诊断 | **518/543 项未报错，25 项失败** | 临时副本在单项失败后继续运行，串行耗时 906 秒 |

全扫的 518 项按顶层调用未抛错统计。其中边车二进制和 PVF 缺失分别导致 `PartyRelaySidecarTests` 与 `RaidSongQuotaTests.RunCoreResources` 报告 `SKIP`，这两项未完成相应场景验证。
待处理内容包括 `character_tutorial_read_flags` 的复制规则缺口、旧库迁移夹具、期限规则以及协议预期。详见 [已知问题](KNOWN_ISSUES.md)。

以下两节保留早期快照的原始验证范围。

## 1. 公开初始化本地验证（2026-12-09）

执行环境：Windows x64（未启用 Docker，未连接生产库或运行常驻游戏服）。

| 检查项 | 环境 / 命令 | 结果 | 说明 |
| --- | --- | --- | --- |
| Rust 边车静态检查与单测 | `rustc 1.96.1` / `cargo 1.96.1`：`cargo check --locked`、`cargo test --locked`（`Tools/PartyRelaySidecar`） | **PASS**（0 警告、0 错误；3/3 单测通过） | 含 RFC 5737 脱敏后的 `carrier_pool_rules`、有向腿首包缓冲及超时重绑测试 |
| Python 迁移脚本与卫生守卫 | `Python 3.10.11`：`py_compile` + `python scripts/check_public_hygiene.py` | **PASS**（退出码 0） | 0 命中非 RFC 5737 公网 IP、本机盘符、PEM 私钥、Token 或违规大文件/二进制 |
| GitHub YAML 表单与工作流语法 | 解析 `.github/ISSUE_TEMPLATE/*.yml` 与 `.github/workflows/ci.yml` | **PASS** | 全部 YAML 合法 |
| `.NET 10` 解决方案构建与架构检查 | 打包开发机仅安装 `.NET SDK 6.0.402`（缺 `.NET 10 SDK`） | **待在 `.NET 10 SDK` 环境 / GitHub Actions CI 实测** | `ci.yml` 的 `dotnet-verify` 作业在 `ubuntu-latest` 上安装 `.NET 10` 执行 `dotnet build ServerS5A9.slnx -c Release`、`ArchitectureCheck`、`--help` 与 `--selftest-tcp-list-json` |
| 真实 PVF、MariaDB 实库与完整 Boss 流程 | 本次未执行 | **未执行** | 需要匹配版本的外部 `Script.pvf` 及独立 MariaDB 实例 |

## 2. 历史基线对照记录（2026-12-03，仅 SQLite 单后端导出时）

以下为 `2026-12-03` 在 Windows x64 + `.NET SDK 10.0.404`（未提供真实 `Script.pvf`、清理进程环境变量）上针对导出基线实测的参考记录，明细归档在 `docs/validation/`：

| 项目 | 历史结果 | 范围说明 |
| --- | --- | --- |
| 三项目 Release 构建 | 通过，退出码 0 | 0 警告、0 错误（`DfoServer`、`PvfLib`、`ArchitectureCheck`；早于 Dec 8–9 MariaDB/边车改动） |
| 架构工具自测 | 通过，退出码 0 | `PASS 21 architecture assertions` |
| `--help` 与 `--selftest-tcp-list-json` | 通过，退出码 0 | 入口与 TCP 测试注册表可用（未执行 TCP 套件） |
| `--selftest-core` | **失败，退出码 1** | 停在 `PreyTeamProtocolTests.cs:117`（已在 main 修复） |

历史基线核心自测首个错误（导出副本与原部署程序集均在同一位置复现）：

```text
Server failed: System.InvalidOperationException: FAIL: 普通普雷创建者默认第1队第1格，仍保留原加入顺序Slot0
at DfoServer.PreyTeamProtocolTests.RunCore() ... PreyTeamProtocolTests.cs:117
at DfoServer.SelfTestRunner.RunCoreAsync(...) ... SelfTestRunner.cs:26
```

上述失败前已完成引导终局回候战、攻坚通关公告、漩涡常驻遭遇、失落之地门禁、眩惑边界、发行默认、导入保护及普雷资源/战场等断言；自测在首个错误处停止，后续核心项未在该次执行中覆盖。
