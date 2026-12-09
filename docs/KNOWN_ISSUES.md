# 已知问题与后续修复入口

## 核心自测：普雷创建者位置断言失败

2026-12-03 整理本包时，在 Windows + .NET SDK 10.0.404、清理 `DFO*` / `S5A9*` / `GM_ACCEPT*` 进程环境变量且没有实际 PVF 的条件下，执行 `--selftest-core`，首个失败为：

```text
FAIL: 普通普雷创建者默认第1队第1格，仍保留原加入顺序Slot0
```

位置：`Server/DfoServer/SelfTests/PreyTeamProtocolTests.cs:117`，由 `SelfTestRunner.cs:26` 调用。断言期望创建后的唯一成员为 `Squad: 1, PreyPosition: 11, Slot: 0`。本次未进一步判断是业务实现、夹具还是断言期望需要修正。

同样命令使用来源版本的原部署程序集再跑一次，也在相同断言停止，退出码均为 1。因此这是本次导出前即可复现的问题，不是打包后新增的失败。本包保留此失败，便于团队在同一基线上修复；其后的核心用例没有被此次执行覆盖。

## 漩涡完整流程边界

本版本的黑白世界入口显示已由用户实机双开截图确认，并完成正式部署。修复处理区域 30 / 31 的 1525 展示占位：有效 pending 立即占位，安装 Run 后按 Active 成员保持，逐人释放；安全位置与展示占位分开维护，迁移显示时先删除旧区再添加目标区。

历史专项验证曾通过：世界生命周期 138 条、战况／发送 574 条、普通核心 TCP 11991 条、引导核心 TCP 2122 条、恢复 2507 条断言。这些是来源版本保留的历史结果，本次打包没有重新执行这些专项验证。

扩展引导、完整团队及独立四人流程此前未全通过；冻结基线也在相同方法及错误处停止。完整黑白 Boss 流程仍未实机验收。请区分入口 UI 验收、端口握手、专项合成/TCP 回归与完整攻坚流程的结论。

建议从这些源码入口继续调查：

- `Game/Raids/AntonRaidBattle.Fiendwar*.cs`、`Game/Raids/FiendwarBattlefield.cs`：战场和世界占位。
- `Game/Session/GameSession.Fiendwar*.cs`、`Game/Dungeons/PartyDungeonService.Fiendwar*.cs`：会话、进图和恢复。
- `Network/Projection/FiendwarResidentEntryProjection.cs`：原生入口展示。
- `SelfTests/FiendwarRecoveryTests.WorldDisplay.cs`、`SelfTests/FiendwarBattlefieldTests.WorldDisplay.cs`：占位及显示断言。
- `SelfTests/Tcp/FiendwarAreaEntryTcpTests*.cs`、`FiendwarRaidTcpTests*.cs`：更多入口与团队回归。

## 资源与发布说明

PVF 和可选 world 文件需在团队内另行提供并对齐版本。没有 PVF 的核心自测不能代替游戏资源和 TCP 回归；未配置 world 时使用空显示几何覆盖。

源码保留现有默认开发账号入口，行为未改动。第三方许可正文及整体授权现状见根目录 `THIRD-PARTY.md`。本包未包含桌面启动器、客户端和自动部署环境。
