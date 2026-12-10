#!/usr/bin/env bash
set -euo pipefail

# ServerS5A9 non-Docker local / bare-metal launcher (aligned with Docker mainline).
# Default storage: MariaDB 10.11+ (set S5A9_STORAGE_PROVIDER=Sqlite for solo local trial only).

root="$(cd -- "$(dirname -- "$0")" && pwd)"
DOTNET_BIN="${S5A9_DOTNET:-dotnet}"
BUILD_CONFIG="${S5A9_BUILD_CONFIG:-Release}"

case "$(uname -s)" in
  Darwin) os=osx ;;
  Linux) os=linux ;;
  MINGW*|MSYS*|CYGWIN*) os=win ;;
  *) echo "[ERROR] Unsupported platform: $(uname -s)" >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64|amd64) arch=x64 ;;
  arm64|aarch64) arch=arm64 ;;
  *) echo "[ERROR] Unsupported architecture: $(uname -m)" >&2; exit 1 ;;
esac

has_arg() {
  local needle="$1"
  shift
  local arg
  for arg in "$@"; do
    if [[ "$arg" == "$needle" ]]; then
      return 0
    fi
  done
  return 1
}

is_passthrough_cmd() {
  [[ $# -gt 0 ]] || return 1
  case "$1" in
    --help|-h|--selftest*|--scan-*|--pvf-*|--inspect*|--anton-probe|--gm|--prepare-*|--import-characters|--hosted-eligibility-fake-host)
      return 0
      ;;
  esac
  return 1
}

resolve_runner() {
  RUNNER_KIND=""
  RUNNER_PATH=""

  # 1. Standalone published directory (script sits beside DfoServer binary or DfoServer.dll)
  if [[ -x "$root/DfoServer" ]]; then
    RUNNER_KIND="bin"
    RUNNER_PATH="$root/DfoServer"
    return 0
  fi
  if [[ -f "$root/DfoServer.dll" ]]; then
    RUNNER_KIND="dll"
    RUNNER_PATH="$root/DfoServer.dll"
    return 0
  fi

  # 2. Repo build output (prefers Release; override via S5A9_BUILD_CONFIG=Debug)
  local repo_dll="$root/Server/DfoServer/bin/${BUILD_CONFIG}/net10.0/DfoServer.dll"
  if [[ -f "$repo_dll" ]]; then
    RUNNER_KIND="dll"
    RUNNER_PATH="$repo_dll"
    return 0
  fi

  # 3. Packaged dist/<os>-<arch>/DfoServer fallback
  if [[ -x "$root/dist/${os}-${arch}/DfoServer" ]]; then
    RUNNER_KIND="bin"
    RUNNER_PATH="$root/dist/${os}-${arch}/DfoServer"
    return 0
  fi

  # 4. Auto-build from source repo if ServerS5A9.slnx is present
  if [[ -f "$root/ServerS5A9.slnx" ]]; then
    if ! command -v "$DOTNET_BIN" >/dev/null 2>&1; then
      echo "[ERROR] .NET 10 SDK ('${DOTNET_BIN}') was not found on PATH." >&2
      echo "[ERROR] Install .NET 10 SDK (https://dotnet.microsoft.com/download/dotnet/10.0) or set S5A9_DOTNET." >&2
      exit 1
    fi
    echo "[INFO] DfoServer (${BUILD_CONFIG}) not built yet; running: ${DOTNET_BIN} build ServerS5A9.slnx -c ${BUILD_CONFIG}"
    "$DOTNET_BIN" build "$root/ServerS5A9.slnx" -c "$BUILD_CONFIG"
    if [[ -f "$repo_dll" ]]; then
      RUNNER_KIND="dll"
      RUNNER_PATH="$repo_dll"
      return 0
    fi
  fi

  echo "[ERROR] DfoServer was not found." >&2
  echo "[ERROR] Build first: dotnet build ServerS5A9.slnx -c ${BUILD_CONFIG}" >&2
  exit 1
}

exec_server() {
  if [[ "$RUNNER_KIND" == "bin" ]]; then
    exec "$RUNNER_PATH" "$@"
  fi
  if ! command -v "$DOTNET_BIN" >/dev/null 2>&1; then
    echo "[ERROR] .NET 10 runtime/SDK ('${DOTNET_BIN}') was not found on PATH." >&2
    exit 1
  fi
  exec "$DOTNET_BIN" "$RUNNER_PATH" "$@"
}

resolve_runner

# Pass through diagnostic / self-test / help commands directly without injecting serve defaults
if is_passthrough_cmd "$@"; then
  exec_server "$@"
fi

# Resolve Script.pvf (unless caller explicitly supplied --pvf-path)
PVF_PATH=""
if ! has_arg "--pvf-path" "$@"; then
  if [[ -n "${S5A9_PVF_PATH:-}" ]]; then
    PVF_PATH="${S5A9_PVF_PATH}"
  elif [[ -f "$root/runtime/resources/Script.pvf" ]]; then
    PVF_PATH="$root/runtime/resources/Script.pvf"
  elif [[ -f "$root/Script.pvf" ]]; then
    PVF_PATH="$root/Script.pvf"
  elif [[ -f "$root/Data/Pvf/Script.pvf" ]]; then
    PVF_PATH="$root/Data/Pvf/Script.pvf"
  fi

  if [[ -z "$PVF_PATH" || ! -f "$PVF_PATH" ]]; then
    echo "[ERROR] Script.pvf was not found." >&2
    if [[ -n "${S5A9_PVF_PATH:-}" ]]; then
      echo "[ERROR] S5A9_PVF_PATH points to a missing file: ${S5A9_PVF_PATH}" >&2
    fi
    echo "[ERROR] Place your client-matched Script.pvf at one of:" >&2
    echo "        - ${root}/runtime/resources/Script.pvf" >&2
    echo "        - ${root}/Script.pvf" >&2
    echo "        Or export S5A9_PVF_PATH=/path/to/Script.pvf before running this script." >&2
    exit 1
  fi
fi

# Storage backend (default MariaDb; optional Sqlite solo trial fallback)
STORAGE_PROVIDER="${S5A9_STORAGE_PROVIDER:-MariaDb}"
if [[ "$STORAGE_PROVIDER" != "MariaDb" && "$STORAGE_PROVIDER" != "Sqlite" ]]; then
  echo "[ERROR] S5A9_STORAGE_PROVIDER must be 'MariaDb' or 'Sqlite' (got: '${STORAGE_PROVIDER}')." >&2
  exit 1
fi

if [[ "$STORAGE_PROVIDER" == "MariaDb" ]] && ! has_arg "--storage-provider" "$@"; then
  if [[ -z "${S5A9_MARIADB_CONNECTION:-}" ]] && ! has_arg "--mariadb-connection-string" "$@"; then
    DB_HOST="${S5A9_DB_HOST:-${MARIADB_HOST:-127.0.0.1}}"
    DB_PORT="${S5A9_DB_PORT:-${MARIADB_PORT:-3306}}"
    DB_NAME="${S5A9_DB_NAME:-${MARIADB_DATABASE:-dnf95}}"
    DB_USER="${S5A9_DB_USER:-${MARIADB_USER:-dnf95}}"
    DB_PASS="${S5A9_DB_PASSWORD:-${MARIADB_PASSWORD:-}}"
    if [[ -z "$DB_PASS" ]]; then
      echo "[ERROR] MariaDB credentials are required when S5A9_STORAGE_PROVIDER=MariaDb." >&2
      echo "        Recommended (MariaDB 10.11+):" >&2
      echo "          export S5A9_DB_PASSWORD='<your-db-password>'" >&2
      echo "          # optional: S5A9_DB_HOST=127.0.0.1 S5A9_DB_PORT=3306 S5A9_DB_NAME=dnf95 S5A9_DB_USER=dnf95" >&2
      echo "          # or export S5A9_MARIADB_CONNECTION='Server=127.0.0.1;Port=3306;Database=dnf95;Uid=dnf95;Pwd=<DB_PASSWORD>;'" >&2
      echo "        Solo local trial without MariaDB (archived, unmaintained):" >&2
      echo "          S5A9_STORAGE_PROVIDER=Sqlite ./start-server.sh" >&2
      exit 1
    fi
    # Pass via environment variable only; never expose password in process argv or stdout
    export S5A9_MARIADB_CONNECTION="Server=${DB_HOST};Port=${DB_PORT};Database=${DB_NAME};Uid=${DB_USER};Pwd=${DB_PASS};"
  fi
fi

# Runtime data, log, and resources directories
if [[ -f "$root/ServerS5A9.slnx" ]]; then
  if [[ "$STORAGE_PROVIDER" == "Sqlite" ]]; then
    DEFAULT_DATA_DIR="$root/runtime/sqlite-data"
  else
    DEFAULT_DATA_DIR="$root/runtime/data"
  fi
  DEFAULT_LOG_DIR="$root/runtime/logs"
  DEFAULT_RESOURCES_DIR="$root/Server/DfoServer/Resources"
else
  if [[ "$STORAGE_PROVIDER" == "Sqlite" ]]; then
    DEFAULT_DATA_DIR="$root/sqlite-data"
  else
    DEFAULT_DATA_DIR="$root/data"
  fi
  DEFAULT_LOG_DIR="$root/logs"
  DEFAULT_RESOURCES_DIR="$root/Resources"
fi

DATA_DIR="${S5A9_DATA_DIR:-$DEFAULT_DATA_DIR}"
LOG_DIR="${S5A9_LOG_DIR:-$DEFAULT_LOG_DIR}"
RESOURCES_DIR="${S5A9_RESOURCES_DIR:-$DEFAULT_RESOURCES_DIR}"

mkdir -p "$DATA_DIR" "$LOG_DIR"

SERVER_IP="${S5A9_SERVER_IP:-127.0.0.1}"
if [[ -n "${S5A9_LISTEN_IP:-}" ]]; then
  LISTEN_IP="${S5A9_LISTEN_IP}"
elif [[ "$SERVER_IP" == "127.0.0.1" ]]; then
  LISTEN_IP="127.0.0.1"
else
  LISTEN_IP="0.0.0.0"
fi

CHANNEL_PORT="${S5A9_CHANNEL_PORT:-23100}"
GAME_PORT="${S5A9_GAME_PORT:-23101}"
NATIVE_PORT="${S5A9_NATIVE_PORT:-23106}"
CHANNEL_ENTRY_BASE="${S5A9_CHANNEL_ENTRY_PORT_BASE:-23300}"
RECHARGE_WEB_PORT="${S5A9_RECHARGE_WEB_PORT:-23104}"
GM_PORT="${S5A9_GM_PORT:-0}"
GM_WEB_PORT="${S5A9_GM_WEB_PORT:-0}"
REGISTRATION_PORT="${S5A9_REGISTRATION_PORT:-0}"
AUTO_REGISTER="${S5A9_AUTO_REGISTER:-On}"
FILE_LOGS="${S5A9_FILE_LOGS:-On}"
PARTY_RELAY="${S5A9_PARTY_RELAY:-On}"
PARTY_RELAY_MODE="${S5A9_PARTY_RELAY_MODE:-InProcess}"
PARTY_RELAY_BASE_PORT="${S5A9_PARTY_RELAY_BASE_PORT:-30000}"
PARTY_RELAY_POOL="${S5A9_PARTY_RELAY_POOL:-64}"
PARTY_RELAY_REBIND_TIMEOUT="${S5A9_PARTY_RELAY_REBIND_TIMEOUT:-60}"
SCHEMA_CHECK="${S5A9_MARIADB_SCHEMA_CHECK:-AutoInit}"

ARGS=()
add_default() {
  local flag="$1"
  local val="$2"
  shift 2
  if ! has_arg "$flag" "$@"; then
    ARGS+=("$flag" "$val")
  fi
}

add_default "--server-ip" "$SERVER_IP" "$@"
add_default "--listen-ip" "$LISTEN_IP" "$@"
add_default "--channel-port" "$CHANNEL_PORT" "$@"
add_default "--game-port" "$GAME_PORT" "$@"
add_default "--native-port" "$NATIVE_PORT" "$@"
add_default "--channel-entry-port-base" "$CHANNEL_ENTRY_BASE" "$@"
add_default "--recharge-web-port" "$RECHARGE_WEB_PORT" "$@"
add_default "--gm-port" "$GM_PORT" "$@"
add_default "--gm-web-port" "$GM_WEB_PORT" "$@"
add_default "--auto-register" "$AUTO_REGISTER" "$@"
add_default "--file-logs" "$FILE_LOGS" "$@"
add_default "--storage-provider" "$STORAGE_PROVIDER" "$@"
add_default "--data-dir" "$DATA_DIR" "$@"
add_default "--log-dir" "$LOG_DIR" "$@"
add_default "--party-relay" "$PARTY_RELAY" "$@"
add_default "--party-relay-mode" "$PARTY_RELAY_MODE" "$@"
add_default "--party-relay-base-port" "$PARTY_RELAY_BASE_PORT" "$@"
add_default "--party-relay-pool" "$PARTY_RELAY_POOL" "$@"
add_default "--party-relay-rebind-timeout" "$PARTY_RELAY_REBIND_TIMEOUT" "$@"

if [[ -n "$PVF_PATH" ]]; then
  add_default "--pvf-path" "$PVF_PATH" "$@"
fi
if [[ -d "$RESOURCES_DIR" ]]; then
  add_default "--resources-dir" "$RESOURCES_DIR" "$@"
fi
if [[ "$STORAGE_PROVIDER" == "MariaDb" ]] && ! has_arg "--storage-provider" "$@"; then
  add_default "--mariadb-schema-check" "$SCHEMA_CHECK" "$@"
fi
if [[ "$REGISTRATION_PORT" != "0" ]]; then
  add_default "--registration-port" "$REGISTRATION_PORT" "$@"
fi
if [[ -n "${S5A9_PUBLIC_ADDRESS:-}" ]]; then
  add_default "--public-address" "${S5A9_PUBLIC_ADDRESS}" "$@"
fi
if [[ "$PARTY_RELAY_MODE" == "Sidecar" ]]; then
  add_default "--party-relay-endpoint" "${S5A9_PARTY_RELAY_ENDPOINT:-unix:///run/dnf95/party-relay.sock}" "$@"
fi

# Auto-detect sibling DisplayCompat.world.json alongside Script.pvf (or explicit env var)
if ! has_arg "--display-world-path" "$@"; then
  WORLD_PATH="${S5A9_DISPLAY_WORLD_PATH:-}"
  if [[ -z "$WORLD_PATH" && -n "$PVF_PATH" ]]; then
    pvf_dir="$(cd -- "$(dirname -- "$PVF_PATH")" && pwd)"
    if [[ -f "$pvf_dir/DisplayCompat.world.json" ]]; then
      WORLD_PATH="$pvf_dir/DisplayCompat.world.json"
    fi
  fi
  if [[ -n "$WORLD_PATH" && -f "$WORLD_PATH" ]]; then
    ARGS+=(--display-world-path "$WORLD_PATH")
  fi
fi

echo "============================================================"
echo " ServerS5A9 (Non-Docker Bare-Metal Launcher)"
echo "------------------------------------------------------------"
echo " Binary      : ${RUNNER_PATH}"
echo " Storage     : ${STORAGE_PROVIDER}"
if [[ "$STORAGE_PROVIDER" == "Sqlite" ]]; then
  echo " [WARN] SQLite is archived for solo local trial only; use MariaDB 10.11+ for multiplayer."
fi
echo " Address     : listen=${LISTEN_IP}, advertised=${SERVER_IP}"
echo " Game Ports  : channel=${CHANNEL_PORT}, game=${GAME_PORT}, native=${NATIVE_PORT}, entries=${CHANNEL_ENTRY_BASE}+"
echo " Client Web  : http://${LISTEN_IP}:${RECHARGE_WEB_PORT} (recharge/client page)"
if has_arg "--gm-web-port" "$@"; then
  echo " GM API      : configured via CLI --gm-web-port (use Cec1c/PurpleMagic for Web UI)"
elif [[ "$GM_WEB_PORT" != "0" ]]; then
  echo " GM API      : http://${LISTEN_IP}:${GM_WEB_PORT}/api/admin/v1/meta (use Cec1c/PurpleMagic for Web UI)"
else
  echo " GM API      : disabled (set S5A9_GM_WEB_PORT=23103 + S5A9_GM_TOKEN to enable)"
fi
echo " Auto-Reg    : ${AUTO_REGISTER} | File Logs / Audit: ${FILE_LOGS}"
echo " Script.pvf  : ${PVF_PATH:-(from CLI --pvf-path)}"
echo " Data / Logs : ${DATA_DIR} | ${LOG_DIR}"
echo "============================================================"

# Note: S5A9_GM_TOKEN, S5A9_REGISTRATION_CERTIFICATE, and S5A9_MARIADB_CONNECTION
# are read directly from process environment by DfoServer.
exec_server "${ARGS[@]}" "$@"
