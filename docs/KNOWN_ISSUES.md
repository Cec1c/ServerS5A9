# 已知问题与后续修复入口

## 无 PVF 核心自测（2026-12-19）

`--selftest-core` 在 Windows 和 Linux 容器中均首先停在 `CharacterRenameCardTests.cs:125`。
角色订婚后解约且未举办婚礼时，持久化记录可能含有 `"Wedding": null`。
`CharacterRepository.Deletion.cs:116` 的 `HasUnsettledWeddingGift` 读取到该字段后继续查找 `Gifts`，会抛出 `InvalidOperationException`，中断删角。

[隔离全扫](VALIDATION.md) 的 543 项中记录了 25 项失败。后续优先核对以下持久化和迁移问题。

- 为婚礼信息缺失、为空及含未结礼金的记录分别验证删角行为。
- `character_tutorial_read_flags` 尚未纳入 `CharacterRepository.CopyTables.cs` 的复制或忽略规则。同步核对删角夹具、周重置、认证和练习次数测试。
- `AdventureNameTests`、`AdventureRepresentativeTests`、`AdventureExpeditionTests` 的旧库夹具给 `account_adventures` 提供 11 个值，当前表已有 12 列。
- `RaidSongQuotaRepositoryTests` 在 `InviteEventStore.EnsureInviteAccount` 触发 SQLite 外键约束失败，需核对夹具的账户数据。

后续还需统一忽略绝对日期时的相对期限规则，复核玩法、协议和管理接口的历史预期，并评估核心自测的分片运行时间。现阶段 `ci-required` 不包含该套件。

## 已解决的普雷创建者位置断言

2026-12-03 导出基线曾在 `PreyTeamProtocolTests.cs:117` 失败。`main` 上的普通普雷团长建团时尚未分队，初始值为 `Squad: 0, PreyPosition: 0, Slot: 0`。更新后的 `PreyTeamProtocolTests.cs:124–125` 已在 2026-12-19 复测通过。

带 PVF 的 `PreyGuideTests.cs:168` 仍对普通模式保留旧位置预期，需在匹配资源下另行核对。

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
