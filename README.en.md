<div align="center">

<img src="docs/images/readme-mascot.jpg" alt="ServerS5A9 DNF95 .NET 10 Game Server" width="380">

# ServerS5A9

[![Runtime: C# / .NET 10](https://img.shields.io/static/v1?label=Runtime&message=C%23%20%2F%20.NET%2010&color=512BD4&style=flat-square&logo=dotnet&logoColor=white)](global.json) [![Sidecar: Rust 2021](https://img.shields.io/static/v1?label=Sidecar&message=Rust%202021&color=DEA584&style=flat-square&logo=rust&logoColor=white)](Tools/PartyRelaySidecar/Cargo.toml) [![Storage: SQLite & MariaDB](https://img.shields.io/static/v1?label=Storage&message=SQLite%20%26%20MariaDB&color=003545&style=flat-square&logo=mariadb&logoColor=white)](Server/DfoServer/Sqlite/mariadb_schema.sql) [![CI](https://img.shields.io/github/actions/workflow/status/Cec1c/ServerS5A9/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/Cec1c/ServerS5A9/actions/workflows/ci.yml) [![License: GPL-3.0](https://img.shields.io/static/v1?label=License&message=GPL-3.0&color=2563EB&style=flat-square)](LICENSE) [![Stars](https://img.shields.io/github/stars/Cec1c/ServerS5A9?style=flat-square&label=stars)](https://github.com/Cec1c/ServerS5A9/stargazers)

An independent C# / .NET 10 game server targeting CN-oriented DNF 95 (`S5A9` / CP936 Simplified Chinese clients), featuring dual SQLite & MariaDB 10.11+ storage, a zero-GC Rust UDP party-relay sidecar, a standalone read-only PVF parser, and compile-time Roslyn architecture guards.

[简体中文](README.md) ｜ [Quick Start](#quick-start) ｜ [Architecture & Modules](#architecture-and-modules) ｜ [Known Boundaries](docs/KNOWN_ISSUES.md) ｜ [Contributing](CONTRIBUTING.md) ｜ [DNF90 Sister Repo ServerS5A3](https://github.com/Cec1c/ServerS5A3)

</div>

> [!NOTE]
> `ServerS5A9` targets **CN-oriented DNF 95 (`S5A9` / CP936 Simplified Chinese clients)** (chat and text codecs use CP936; pure JP CP932 clients require additional encoding/protocol adaptation and are not drop-in interchangeable). It is independent in protocol, schema, and tech stack from its Go-based DNF 90 sister repository [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3). This repository contains **server and tooling source code only**—it does not bundle game client executables, a desktop launcher, `Script.pvf`, `DisplayCompat.world.json`, or player databases.

## Key Capabilities

- **Broad Level-95 Domain Coverage**: `Server/DfoServer/Game` implements 44 domain modules spanning authentication, characters, inventory/reinforcement/amplification, quest chains, Adventure Club & expeditions, Auction House & gold consignment, Guilds & guild cargo, Marriage, PvP Arena, Battle Pass, and endgame raids/dungeons including Anton, Luke, Fiend War, Prey-Isys, Pandemonium War (`TagEvildom`), Imperial Arena, Strongway 2019, and Epic Road 2019.
- **Dual SQLite / MariaDB 10.11+ Persistence**: Ships with zero-config SQLite (`SaveVersion = 225`, 292 tables) for local runs and self-tests, plus a high-concurrency MariaDB InnoDB backend (`--storage-provider MariaDb`) backed by `MySqlConnector 3.0.0` and `Tools/DbMigrate/` with three-layer lossless migration verification (row counts, core asset aggregates, and per-table sorted SHA-256).
- **Dual-Mode UDP Party Relay (In-Process C# + Rust Sidecar)**: Allocates isolated UDP relay ports per party/PvP room with same-carrier `/16` CGNAT handoff and idle timeout rebinding. High-concurrency deployments can offload the datagram hot path to `Tools/PartyRelaySidecar` (Rust 2021 + Tokio + socket2, configured for static Linux `musl` builds) via `--party-relay-mode Sidecar`.
- **Standalone Read-Only `PvfLib` & Compile-Time Architecture Guard**: `Tools/PvfLib` parses `nkpi` and `protected_nkpi` archives with byte-budgeted LRU caching and zero server dependencies. `Tools/ArchitectureCheck` runs as a Roslyn analyzer during builds (`TreatWarningsAsErrors=true`) to enforce layering across `Game`, `GameWorld`, `Network`, and `Persistence`.
- **Embedded Management & Extension Modules**: Includes a localhost/token-gated GM web workbench adapted from `S5A9GmTool` (MIT, disabled by default via `--gm-web-port 0`), along with Fame leaderboard, Lane4 account stats/ranking/activeness, Seria Invite web event, and Woodpecker anti-cheat reporting modules.

## Relationship to `ServerS5A3`

| Aspect | [Cec1c/ServerS5A3](https://github.com/Cec1c/ServerS5A3) (DNF 90) | `Cec1c/ServerS5A9` (DNF 95, this repo) |
| --- | --- | --- |
| Target Game Era | DNF 90 (`official-24.9`) | CN-oriented DNF 95 (`S5A9` / CP936 Simplified Chinese, level cap 95, `SaveVersion = 225`) |
| Primary Stack | Go 1.26.5 + MariaDB 11.8 + Docker Linux | C# / .NET 10 + Rust 2021 sidecar + SQLite / MariaDB 10.11+ |
| Endgame Content | Level-90 raids and dungeons | Harlem / Tayberrs / Fiend War / Prey-Isys / Pandemonium War / Imperial Arena / Battle Pass |
| Party UDP Relay | In-process Go forwarding | In-process C# + optional standalone Rust `dnf95-party-relay` sidecar |
| GM & Extensions | GM split out to `PurpleMagic` | Embedded `GmWeb/` (off by default) + Fame / Invite / Woodpecker / Lane4 modules |

## Quick Start

### Prerequisites

- **Required**: Stable **.NET 10 SDK** (see [global.json](global.json); the runtime alone cannot compile, and initial restore requires NuGet access).
- **External Game Assets (for running the server)**: Supply a client-matched `Script.pvf` (record its SHA-256 for reproducible bug reports) and optionally `DisplayCompat.world.json` for matching client display geometry (omitting it falls back to an empty overlay).
- **Optional Toolchains**: Rust 1.85+ (for `Tools/PartyRelaySidecar`), MariaDB 10.11+ and Python 3.10+ / `PyMySQL` (for MariaDB migration).

### 1. Build Solution & Run Architecture Checks

Building does not require `Script.pvf` or a player database:

```bash
dotnet build ServerS5A9.slnx -c Release
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --help
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build
```

### 2. Local SQLite Launch (Isolated Runtime Directory)

Relative resource paths resolve against the assembly directory, so pass absolute paths and create a fresh runtime directory per run to avoid leftover `Logs/stop.request` markers blocking startup.

Windows PowerShell example (replace `<PATH_TO_SCRIPT_PVF>` with your local `Script.pvf`):

```powershell
$root = (Get-Location).Path
$pvf = (Resolve-Path '<PATH_TO_SCRIPT_PVF>').Path
$run = Join-Path $root ('runtime\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $run -ErrorAction Stop | Out-Null
$dll = Join-Path $root 'Server\DfoServer\bin\Release\net10.0\DfoServer.dll'
$resources = Join-Path $root 'Server\DfoServer\Resources'

dotnet $dll `
  --listen-ip 127.0.0.1 --server-ip 127.0.0.1 --public-address 127.0.0.1 `
  --channel-port 15100 --game-port 15101 --native-port 15106 --channel-entry-port-base 15300 `
  --party-relay On --party-relay-base-port 15200 --party-relay-pool 64 `
  --gm-port 0 --gm-web-port 0 --registration-port 0 --recharge-web-port 15104 `
  --pvf-path $pvf --resources-dir $resources `
  --data-dir "$run\Data" --log-dir "$run\Logs" --file-logs On
```

To shut down cleanly, press `Ctrl+C` or create an empty `Logs/stop.request` file inside that run directory and wait for graceful exit. `start-server.bat` and `start-server.sh` remain available as Debug launch helpers (build with `dotnet build ServerS5A9.slnx -c Debug` first).

> [!WARNING]
> **Security Notice Before Public Exposure**: The source retains the default development account `10000` with its demo digest (`Server/DfoServer/Game/Auth/LoginCredentials.cs`) and auto-registers unknown accounts on login. In addition, `--recharge-web-port` listens on `23104` by default (an in-game virtual Cera/Black Diamond simulation page—not a real payment gateway). Review and lock down development login, disable or firewall port `23104`, and configure `--gm-token` and HTTPS registration certificates before exposing any instance publicly. See [SECURITY.md](SECURITY.md) for the hardening checklist.

### 3. Switch to MariaDB 10.11+ & Migrate Existing Saves (Optional)

```bash
# 1) Regenerate mariadb_schema.sql from the SQLite DDL baseline if needed
python Tools/DbMigrate/generate_mariadb_schema.py

# 2) Losslessly migrate SQLite game.db to MariaDB (opens SQLite read-only) with 3-layer verification
python Tools/DbMigrate/migrate_sqlite_to_mariadb.py \
  --sqlite /path/to/game.db \
  --host 127.0.0.1 --port 3306 --user <DB_USER> --password <DB_PASSWORD> --database dnf95 \
  --init-schema --schema Server/DfoServer/Sqlite/mariadb_schema.sql

# 3) Run DfoServer against MariaDB (or pass the connection string via S5A9_MARIADB_CONNECTION)
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll \
  --storage-provider MariaDb \
  --mariadb-connection-string "Server=127.0.0.1;Port=3306;Database=dnf95;Uid=<DB_USER>;Pwd=<DB_PASSWORD>;" \
  --mariadb-schema-check Strict \
  --pvf-path /path/to/Script.pvf --resources-dir ./Server/DfoServer/Resources
```

### 4. Build & Attach the Rust UDP Party-Relay Sidecar (Optional)

```bash
# Test and build the sidecar
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
cargo build --manifest-path Tools/PartyRelaySidecar/Cargo.toml --release --locked

# Run sidecar (Linux defaults to unix:///run/dnf95/party-relay.sock; Windows can use http://127.0.0.1:29999)
./Tools/PartyRelaySidecar/target/release/dnf95-party-relay \
  --bind-ip 0.0.0.0 --public-address <PUBLIC_IPV4> \
  --base-port 30000 --pool-size 128 --rebind-timeout 60 \
  --control unix:///run/dnf95/party-relay.sock
```

Then attach `DfoServer` with:

```text
--party-relay On --party-relay-mode Sidecar --party-relay-endpoint unix:///run/dnf95/party-relay.sock
```

## Architecture and Modules

| Path | Responsibility |
| --- | --- |
| `Server/DfoServer/Application` | CLI argument parsing (`ServerCommand.cs`) and entry routing |
| `Server/DfoServer/Game` | 44 domain modules (auth, characters, inventory, quests, adventure, auction, guilds, battle pass, PvP, raids, fame, invite, woodpecker) |
| `Server/DfoServer/GameWorld` | Read-only game world catalogs and rules built from `Script.pvf` |
| `Server/DfoServer/Network` | Protocol parsers, handlers, packet builders, state projections, management HTTP, and UDP party relay |
| `Server/DfoServer/Persistence`, `Sqlite` | Dual SQLite / MariaDB repositories, 225-version migrations, SQL translator, and DDL schemas |
| `Server/DfoServer/Lane4` | Account statistics (`Xiaoyue`), account ranking, and daily activeness extensions |
| `Server/DfoServer/GmWeb`, `InviteWeb`, `WoodpeckerWeb`, `Resources` | Embedded web frontends and runtime rule/channel assets |
| `Server/DfoServer/SelfTests` | Unit, architecture, resource, and isolated TCP regression tests (1,609 `.cs` files) |
| `Tools/PvfLib` | Standalone read-only PVF archive reader for .NET 10 (see [Tools/PvfLib/README.md](Tools/PvfLib/README.md)) |
| `Tools/ArchitectureCheck` | Compile-time Roslyn layering analyzer and its 21 self-test assertions |
| `Tools/PartyRelaySidecar` | Standalone zero-GC Rust 2021 UDP party-relay sidecar (`dnf95-party-relay`) |
| `Tools/DbMigrate` | SQLite-to-MariaDB DDL generator and verified migration CLI |
| `scripts/check_public_hygiene.py` | Public repository hygiene & sanitization guard executed in CI |

## Testing, Validation, and Known Boundaries

> [!IMPORTANT]
> This repository archives known baseline boundaries recorded on the `2026-12-03` export (**for historical reference only—not live `.NET 10` test results for the current commit**): on that historical snapshot, running `--selftest-core` without PVF stopped with exit code 1 at `PreyTeamProtocolTests.cs:117` (Prey-Isys creator default squad slot assertion), and while Fiend War world-entry display and targeted TCP suites were covered, full 4-player and end-to-end Fiend War boss flows still await live verification. Rely on actual `.NET 10 SDK` runs or GitHub Actions `dotnet-verify` for the current commit; see [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) and [docs/VALIDATION.md](docs/VALIDATION.md), and always report `PASS`, `FAIL`, and `SKIP` accurately.

Common read-only and isolated verification commands:

```bash
# 1. Compile-time architecture analyzer self-test
dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build

# 2. Export TCP regression group registry (read-only, no sockets or database created)
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-tcp-list-json

# 3. Core self-tests without PVF (compare first error / SKIP against docs/VALIDATION.md)
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --selftest-core

# 4. Targeted TCP regression groups when a matching Script.pvf is available
dotnet ./Server/DfoServer/bin/Release/net10.0/DfoServer.dll --pvf-path /path/to/Script.pvf --selftest-tcp fiendwar-board-rules,fiendwar-recovery

# 5. Rust sidecar unit tests & repository hygiene guard
cargo test --manifest-path Tools/PartyRelaySidecar/Cargo.toml --locked
python scripts/check_public_hygiene.py
```

## Documentation Index

| Topic | Document |
| --- | --- |
| Baseline provenance, Dec 8–9 evolution, and sanitization | [docs/SOURCE_BASELINE.md](docs/SOURCE_BASELINE.md) |
| Known issues, Prey-Isys assertion, and Fiend War entrypoints | [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md) |
| Local and historical baseline validation records | [docs/VALIDATION.md](docs/VALIDATION.md) |
| Standalone `PvfLib` architecture and caching design | [Tools/PvfLib/README.md](Tools/PvfLib/README.md) |
| Contributing workflow, branch conventions, and checks | [CONTRIBUTING.md](CONTRIBUTING.md) |
| Security policy and public deployment hardening checklist | [SECURITY.md](SECURITY.md) |
| Code of Conduct & third-party license notices | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) · [THIRD-PARTY.md](THIRD-PARTY.md) |

## Acknowledgements & License

- Thanks to **rewio** (`S5A9GmTool`, MIT License) for the GM web console architecture and NPK image decoding components, and to the authors of `Boost.Random` (BSL-1.0) and all upstream .NET and Rust dependencies. See [THIRD-PARTY.md](THIRD-PARTY.md) for full notices and external game asset boundaries.
- Licensed under **GNU General Public License v3.0 (`GPL-3.0-only`)**. See [LICENSE](LICENSE) for the full text.
