# 第三方许可与来源说明

本仓库主体采用 **GNU General Public License v3.0（GPL-3.0-only）** 开源，完整条款见根目录 [LICENSE](LICENSE)。下列第三方源码移植片段与构建依赖保留各自原有许可证与版权声明。

## 源码内移植组件

### 1. S5A9GmTool（MIT License）

早期内嵌 GM 管理网页的功能范围与接口设计迁移自 `S5A9GmTool`（作者 rewio）。该旧版前端网页及 `/gm/*` 路由现已剥离并归档至 `archive/legacy-gmweb/`（不再编译进主程序、不再维护，推荐使用 [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)）。

服务端内继续保留用于 `/api/*` 物品图标与属性预览的移植组件：`Server/DfoServer/Network/Management/ImagePack/*`（NPK 读取、名称解密、图像解码、PNG 编码）、`GmItemStatSpecs.cs`（物品属性映射表）及 `GmItemExtras.cs`，修改了命名空间与可见性，文件头保留来源说明。

```text
MIT License

Copyright (c) 2026 rewio

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the
following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO
EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE
USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### 2. Boost.Random（Boost Software License 1.0）

`Server/DfoServer/Game/Inventory/Services/BoosterBatchRandom.cs` 中的 BTRD 拒绝采样改写自 Boost.Random 的 `binomial_distribution.hpp`。该文件完整保留 `Copyright Steven Watanabe 2010` 与 Boost Software License 1.0 文本，分享与修改时须继续保留。

上游位置：<https://github.com/boostorg/random/blob/develop/include/boost/random/binomial_distribution.hpp>

## 构建与运行依赖

本仓库不携带 NuGet / Cargo / PyPI 编译产物或完整依赖许可汇编；发布编译后的二进制发行版时，应按各上游依赖要求随附对应许可声明。

| 生态 | 依赖包 | 版本 / 声明位置 | 上游许可证 |
| --- | --- | --- | --- |
| .NET / NuGet | `Microsoft.Data.Sqlite` | `10.0.9`（`Server/DfoServer/DfoServer.csproj`） | MIT |
| .NET / NuGet | `SQLitePCLRaw.bundle_e_sqlite3` | `3.0.3`（`Server/DfoServer/DfoServer.csproj`） | Apache-2.0（内嵌 SQLite 为 Public Domain） |
| .NET / NuGet | `MySqlConnector` | `3.0.0`（`Server/DfoServer/DfoServer.csproj`） | MIT |
| .NET SDK | `Microsoft.AspNetCore.App` / Roslyn 分析器 API | `.NET 10 SDK`（`DfoServer.csproj`、`ArchitectureCheck.csproj`） | MIT |
| Rust / Cargo | `tokio` | `1.44` / `Cargo.lock`（`Tools/PartyRelaySidecar/Cargo.toml`） | MIT |
| Rust / Cargo | `socket2` | `0.5`（`Tools/PartyRelaySidecar/Cargo.toml`） | MIT OR Apache-2.0 |
| Rust / Cargo | `serde`、`serde_json` | `1.0`（`Tools/PartyRelaySidecar/Cargo.toml`） | MIT OR Apache-2.0 |
| Python（可选） | `PyMySQL` | 运行 `Tools/DbMigrate/migrate_sqlite_to_mariadb.py` 时按需安装 | MIT |

## 外部游戏资源与美术资产声明

- 游戏客户端可执行文件、`Script.pvf`、`DisplayCompat.world.json`、桌面启动器与玩家存档均不在本仓库中；本仓库不授予任何外部游戏客户端或 PVF 资源的分发许可。
- 内嵌客户端辅助网页与排行界面中附带的静态参考图片（如 `Server/DfoServer/GmWeb/client/banner_top.jpg`、`Server/DfoServer/Resources/Fame/*.png`、`Server/DfoServer/InviteWeb/bg.jpg`）仅作本地调试界面兼容参考，不构成对任何第三方商标或美术素材的额外商业再分发授权；公开发布衍生发行版时请自行核查或替换为自有美术资产。
