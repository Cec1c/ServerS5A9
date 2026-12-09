<div align="center">

<img src="docs/images/readme-mascot.jpg" alt="ServerS5A9 DNF95 .NET 10 Game Server" width="380">

# ServerS5A9

[![Deploy: Docker](https://img.shields.io/static/v1?label=Deploy&message=Docker&color=2496ED&style=flat-square&logo=docker&logoColor=white)](docs/DOCKER_DEPLOYMENT.md) [![Database: MariaDB 10.11+](https://img.shields.io/static/v1?label=Database&message=MariaDB%2010.11%2B&color=003545&style=flat-square&logo=mariadb&logoColor=white)](Server/DfoServer/Sqlite/mariadb_schema.sql) [![Runtime: C# / .NET 10](https://img.shields.io/static/v1?label=Runtime&message=C%23%20%2F%20.NET%2010&color=512BD4&style=flat-square&logo=dotnet&logoColor=white)](global.json) [![Sidecar: Rust 2021](https://img.shields.io/static/v1?label=Sidecar&message=Rust%202021&color=DEA584&style=flat-square&logo=rust&logoColor=white)](Tools/PartyRelaySidecar/Cargo.toml) [![CI](https://img.shields.io/github/actions/workflow/status/Cec1c/ServerS5A9/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Cec1c/ServerS5A9/actions/workflows/ci.yml) [![License: GPL-3.0](https://img.shields.io/static/v1?label=License&message=GPL-3.0&color=2563EB&style=flat-square)](LICENSE) [![Stars](https://img.shields.io/github/stars/Cec1c/ServerS5A9?style=flat-square&label=stars)](https://github.com/Cec1c/ServerS5A9/stargazers)

An open-source C# / .NET 10 game server for DNF 95 built around **Docker + MariaDB 10.11+** for multiplayer deployments, featuring a zero-GC Rust UDP party-relay sidecar, a standalone read-only PVF parser, and compile-time Roslyn architecture guards.

[简体中文](README.md) ｜ [Showcase](#showcase) ｜ [Docker Quick Start](#quick-start-docker--mariadb-default) ｜ [PurpleMagic Ecosystem](#recommended-ecosystem-purplemagic) ｜ [Architecture & Modules](#architecture-and-modules) ｜ [Contributing](CONTRIBUTING.md)

</div>

> [!NOTE]
> This repository contains server and tooling source code only (defaulting to Simplified Chinese / CP936 text encoding). It does not bundle game client executables, a desktop launcher, `Script.pvf`, `DisplayCompat.world.json`, or player saves. **Docker + MariaDB** is the default and actively maintained deployment path; legacy SQLite remains archived for historical reference only and **is no longer supported or maintained in future updates**.

## Key Level-95 Features & Architecture Highlights

- **Pandemonium War & Level-95 Endgame**: Covers level-95 progression and endgame content including **Pandemonium War (`TagEvildom`)**, **Prey-Isys Raid**, **Fiend War**, **Harlem / Tayberrs / Operation: Hope / Pandemonium Rift**, **Imperial Arena**, **Strongway 2019**, **Epic Road 2019**, plus Anton and Luke raids.
- **Rich Town & Account Systems**: 44 domain modules under `Server/DfoServer/Game` powering **Quick Swap**, **Damage Meter**, **Battle Pass**, **Adventure Club & Expeditions**, **Auction House & Gold Consignment**, **Guilds & Guild Cargo**, **Collect Box / Epic Book / Skin Storage / Item Rental**, Marriage, and PvP Arena.
- **Docker + MariaDB 10.11+ Multiplayer Mainline**: Ready-to-run multi-stage `Dockerfile` and `docker-compose.yml` targeting MariaDB InnoDB row-level concurrency (`SaveVersion = 225`, 292 tables, `READ COMMITTED` + `utf8mb4_bin`), paired with `Tools/DbMigrate/` for one-way lossless migration from legacy SQLite archives.
- **Dual-Mode UDP Party Relay (In-Process C# + Rust Sidecar)**: Allocates isolated UDP relay ports per party/PvP room with same-carrier `/16` CGNAT handoff and idle timeout rebinding; peak multiplayer workloads can enable the zero-GC Rust sidecar (`Tools/PartyRelaySidecar`) via Docker `--profile sidecar`.
- **Standalone `PvfLib` & Compile-Time Roslyn Guards**: `Tools/PvfLib` reads `nkpi` and `protected_nkpi` archives with byte-budgeted LRU caching and zero server dependencies; `Tools/ArchitectureCheck` enforces strict module layering at compile time (`TreatWarningsAsErrors=true`).

## Showcase

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/showcase-pandemonium-war.jpg" alt="Pandemonium War loading screen in-game showcase" width="100%"><br>
      <sub><b>Pandemonium War</b> — Season 5 Finale live client loading screen</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/showcase-prey-isys-clear.jpg" alt="Prey-Isys Raid S-Rank clear live screenshot" width="100%"><br>
      <sub><b>Prey-Isys Raid</b> — Live S-Rank clear settlement</sub>
    </td>
  </tr>
  <tr>
    <td align="center" colspan="2">
      <img src="docs/images/showcase-system-menu.jpg" alt="In-game town and system menu showing Quick Swap, Damage Meter, Auction House, Gold Consignment, Pandemonium War, and Raid Shop" width="76%"><br>
      <sub><b>Town & Full System Menu</b> — Quick Swap · Damage Meter · Auction · Gold Consignment · Skin Storage · Collect Box · Pandemonium War · Raid Shop</sub>
    </td>
  </tr>
</table>

## Recommended Ecosystem (PurpleMagic)

This repository focuses on the game server core. We strongly recommend **[Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic)** as the companion GM management console and player launcher:

- **Recommended GM Console**: The legacy embedded `/gm/*` web console has been stripped from `DfoServer` and archived under [archive/legacy-gmweb/](archive/legacy-gmweb/README.md) (no longer compiled or maintained). The server retains the token-gated `/api/*` management HTTP API (`--gm-web-port` + `S5A9_GM_TOKEN`, off by default) for **PurpleMagic** integration.
- **Recommended Player Launcher**: Use **PurpleMagic** for account registration, client updates, and game launch workflows.

## Quick Start (Docker + MariaDB Default)

See **[docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md)** for full configuration options, firewall port tables, MariaDB backup/restore commands, and Rust sidecar scaling.

### 1. Place `Script.pvf` and Configure `.env`

```bash
git clone https://github.com/Cec1c/ServerS5A9.git
cd ServerS5A9

mkdir -p runtime/resources runtime/data runtime/logs
# Place your client-matched Script.pvf (and optional DisplayCompat.world.json)
cp /path/to/Script.pvf runtime/resources/Script.pvf

cp .env.example .env
# Edit .env: replace MARIADB_PASSWORD / MARIADB_ROOT_PASSWORD,
# and set S5A9_SERVER_IP to your reachable LAN/public IPv4 for multiplayer servers
```

### 2. Build and Launch

```bash
# Default stack (MariaDB 10.11 + ServerS5A9)
docker compose up -d --build

# Check container status and logs
docker compose ps
docker compose logs -f servers5a9
```

To offload UDP party traffic to the zero-GC Rust sidecar on high-concurrency servers, set `S5A9_PARTY_RELAY_MODE=Sidecar`, `S5A9_PARTY_RELAY_BASE_PORT=30200`, and `S5A9_PARTY_RELAY_POOL=128` in `.env`, then launch:

```bash
docker compose --profile sidecar up -d
```

> [!WARNING]
> **Security Notice Before Public Exposure**: The source retains the default development account `10000` with its demo digest (`Server/DfoServer/Game/Auth/LoginCredentials.cs`) and auto-registers unknown accounts on login. Port `23104` (`--recharge-web-port`, serving in-game client pages and a virtual Cera simulation page—not a real payment gateway) is bound to `127.0.0.1` only in `docker-compose.yml`. Lock down development login, keep ports `23104` / `23103` isolated, and protect PurpleMagic `/api/*` access with a strong `S5A9_GM_TOKEN` behind HTTPS/VPN before public exposure. See [SECURITY.md](SECURITY.md).

### Local Source Build & Legacy SQLite Note

For development/debugging outside Docker, install stable **.NET 10 SDK** ([global.json](global.json)) and optional Rust 1.85+:

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
```

> **Legacy SQLite Deprecation**: Legacy SQLite code remains only as an archived edge fallback for historical migration and unit tests; **SQLite is no longer supported or maintained going forward**. If you hold a legacy `SaveVersion = 225` `game.db`, migrate it losslessly to MariaDB using `Tools/DbMigrate/migrate_sqlite_to_mariadb.py` as documented in [docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md).

## Architecture and Modules

| Path | Responsibility |
| --- | --- |
| `Dockerfile`, `docker-compose.yml`, `docker/` | Multi-stage `.NET 10 + Rust` image build, MariaDB compose stack, and non-root entrypoint |
| `Server/DfoServer/Application` | CLI argument parsing (`ServerCommand.cs`) and entry routing |
| `Server/DfoServer/Game` | 44 domain modules (characters, inventory, quests, adventure, auction, guilds, battle pass, PvP, raids, Pandemonium War, fame) |
| `Server/DfoServer/GameWorld` | Read-only game world catalogs and rules built from `Script.pvf` |
| `Server/DfoServer/Network` | Protocol parsers, handlers, packet builders, projections, `/api/*` management API, and UDP relay |
| `Server/DfoServer/Persistence`, `Sqlite` | MariaDB 10.11+ mainline persistence, SQL translator, and DDL schemas (plus archived SQLite fallback) |
| `Server/DfoServer/Lane4`, `GmWeb`, `InviteWeb`, `WoodpeckerWeb`, `Resources` | In-game client web views, activeness/ranking/stats extensions, and runtime rules |
| `Server/DfoServer/SelfTests` | Unit, architecture, resource, and isolated TCP regression suites (1,609 `.cs` files) |
| `Tools/PvfLib` | Standalone read-only PVF reader for .NET 10 (see [Tools/PvfLib/README.md](Tools/PvfLib/README.md)) |
| `Tools/ArchitectureCheck` | Compile-time Roslyn layering analyzer and its 21 self-test assertions |
| `Tools/PartyRelaySidecar` | Standalone zero-GC Rust 2021 UDP party-relay sidecar (`dnf95-party-relay`) |
| `Tools/DbMigrate` | Legacy SQLite-to-MariaDB DDL generator and verified lossless migration CLI |
| `archive/legacy-gmweb` | Archived legacy embedded GM web UI (unmaintained; replaced by PurpleMagic) |
| `scripts/check_public_hygiene.py` | Public repository hygiene & sanitization guard executed in CI |

## Testing, Validation, and Known Boundaries

> [!IMPORTANT]
> This repository archives known baseline boundaries recorded on the `2026-12-03` export (**for historical reference only—not live `.NET 10` test results for the current commit**): on that historical snapshot, running `--selftest-core` without PVF stopped with exit code 1 at `PreyTeamProtocolTests.cs:117` (Prey-Isys creator default squad slot assertion), and while Fiend War world-entry display and targeted TCP suites were covered, full 4-player and end-to-end Fiend War boss flows still await live verification. Rely on GitHub Actions `CI` for the current commit; see [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) and [docs/VALIDATION.md](docs/VALIDATION.md).

Common verification commands:

```bash
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
python scripts/check_public_hygiene.py
```

## Documentation Index

| Topic | Document |
| --- | --- |
| Docker + MariaDB deployment, firewall ports, backups & SQLite migration | [docs/DOCKER_DEPLOYMENT.md](docs/DOCKER_DEPLOYMENT.md) |
| Baseline provenance, architecture evolution, and sanitization | [docs/SOURCE_BASELINE.md](docs/SOURCE_BASELINE.md) |
| Known issues and raid investigation entrypoints | [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) |
| Local and historical baseline validation records | [docs/VALIDATION.md](docs/VALIDATION.md) |
| Standalone `PvfLib` architecture and caching design | [Tools/PvfLib/README.md](Tools/PvfLib/README.md) |
| Legacy embedded GM web UI archival notes | [archive/legacy-gmweb/README.md](archive/legacy-gmweb/README.md) |
| Contributing, security hardening, and third-party notices | [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md) · [THIRD-PARTY.md](THIRD-PARTY.md) |

## Acknowledgements, License & Related Projects

- Thanks to **rewio** (`S5A9GmTool`, MIT License) for the NPK image decoding and early management interface design, and to the authors of `Boost.Random` (BSL-1.0) and all upstream .NET, Rust, and MariaDB open-source dependencies. See [THIRD-PARTY.md](THIRD-PARTY.md) for full notices and external asset boundaries.
- Licensed under **GNU General Public License v3.0 (`GPL-3.0-only`)**. See [LICENSE](LICENSE) for the full text.
- Related projects: Recommended GM console & launcher [Cec1c/PurpleMagic](https://github.com/Cec1c/PurpleMagic) · DNF 90 reference repository [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3)
