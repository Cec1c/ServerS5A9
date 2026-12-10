#!/usr/bin/env bash
set -euo pipefail

ROLE="${S5A9_CONTAINER_ROLE:-server}"

# Standalone Rust UDP PartyRelay sidecar container mode
if [[ "${ROLE}" == "party-relay" ]]; then
  RELAY_ARGS=(
    --bind-ip "${S5A9_PARTY_RELAY_BIND_IP:-0.0.0.0}"
    --base-port "${S5A9_PARTY_RELAY_BASE_PORT:-30200}"
    --pool-size "${S5A9_PARTY_RELAY_POOL:-128}"
    --rebind-timeout "${S5A9_PARTY_RELAY_REBIND_TIMEOUT:-60}"
    --control "${S5A9_PARTY_RELAY_ENDPOINT:-unix:///run/dnf95/party-relay.sock}"
  )
  PUBLIC_ADDR="${S5A9_PUBLIC_ADDRESS:-}"
  if [[ -n "${PUBLIC_ADDR}" ]]; then
    RELAY_ARGS+=(--public-address "${PUBLIC_ADDR}")
  elif [[ -n "${S5A9_SERVER_IP:-}" && "${S5A9_SERVER_IP}" != "auto" && "${S5A9_SERVER_IP}" != "connection" ]]; then
    RELAY_ARGS+=(--public-address "${S5A9_SERVER_IP}")
  fi
  exec /usr/local/bin/dnf95-party-relay "${RELAY_ARGS[@]}" "$@"
fi

# Pass-through for diagnostic/inspection CLI commands (--help, --selftest-*, --scan-*)
if [[ $# -gt 0 ]]; then
  case "$1" in
    --help|-h|--selftest*|--scan-*|--pvf-*)
      exec dotnet /app/DfoServer.dll "$@"
      ;;
  esac
fi

PVF_PATH="${S5A9_PVF_PATH:-/app/ext-resources/Script.pvf}"
if [[ ! -f "${PVF_PATH}" ]]; then
  echo "[ERROR] Script.pvf not found at '${PVF_PATH}'." >&2
  echo "[ERROR] Mount your client-matched Script.pvf into ./runtime/resources/Script.pvf before starting." >&2
  exit 1
fi

STORAGE_PROVIDER="${S5A9_STORAGE_PROVIDER:-MariaDb}"

# Build MariaDB connection string via environment variable (never exposed in process argv)
if [[ "${STORAGE_PROVIDER}" == "MariaDb" && -z "${S5A9_MARIADB_CONNECTION:-}" ]]; then
  DB_HOST="${MARIADB_HOST:-mariadb}"
  DB_PORT="${MARIADB_PORT:-3306}"
  DB_NAME="${MARIADB_DATABASE:-dnf95}"
  DB_USER="${MARIADB_USER:-dnf95}"
  DB_PASS="${MARIADB_PASSWORD:-}"
  if [[ -z "${DB_PASS}" ]]; then
    echo "[ERROR] MARIADB_PASSWORD (or S5A9_MARIADB_CONNECTION) is required when S5A9_STORAGE_PROVIDER=MariaDb." >&2
    exit 1
  fi
  export S5A9_MARIADB_CONNECTION="Server=${DB_HOST};Port=${DB_PORT};Database=${DB_NAME};Uid=${DB_USER};Pwd=${DB_PASS};"
fi

# Always listen on 0.0.0.0 inside container so Docker port publishing works even when advertising 127.0.0.1
ARGS=(
  --server-ip "${S5A9_SERVER_IP:-127.0.0.1}"
  --listen-ip "${S5A9_LISTEN_IP:-0.0.0.0}"
  --channel-port "${S5A9_CHANNEL_PORT:-23100}"
  --game-port "${S5A9_GAME_PORT:-23101}"
  --native-port "${S5A9_NATIVE_PORT:-23106}"
  --channel-entry-port-base "${S5A9_CHANNEL_ENTRY_PORT_BASE:-23300}"
  --auto-register "${S5A9_AUTO_REGISTER:-On}"
  --gm-port "${S5A9_GM_PORT:-0}"
  --gm-web-port "${S5A9_GM_WEB_PORT:-0}"
  --recharge-web-port "${S5A9_RECHARGE_WEB_PORT:-23104}"
  --storage-provider "${STORAGE_PROVIDER}"
  --pvf-path "${PVF_PATH}"
  --resources-dir "${S5A9_RESOURCES_DIR:-/app/Resources}"
  --data-dir "${S5A9_DATA_DIR:-/app/data}"
  --log-dir "${S5A9_LOG_DIR:-/app/logs}"
  --file-logs "${S5A9_FILE_LOGS:-On}"
  --party-relay "${S5A9_PARTY_RELAY:-On}"
  --party-relay-mode "${S5A9_PARTY_RELAY_MODE:-InProcess}"
  --party-relay-base-port "${S5A9_PARTY_RELAY_BASE_PORT:-30000}"
  --party-relay-pool "${S5A9_PARTY_RELAY_POOL:-64}"
  --party-relay-rebind-timeout "${S5A9_PARTY_RELAY_REBIND_TIMEOUT:-60}"
)

if [[ "${STORAGE_PROVIDER}" == "MariaDb" ]]; then
  ARGS+=(--mariadb-schema-check "${S5A9_MARIADB_SCHEMA_CHECK:-AutoInit}")
fi

if [[ -n "${S5A9_PUBLIC_ADDRESS:-}" ]]; then
  ARGS+=(--public-address "${S5A9_PUBLIC_ADDRESS}")
fi

if [[ "${S5A9_PARTY_RELAY_MODE:-InProcess}" == "Sidecar" ]]; then
  ARGS+=(--party-relay-endpoint "${S5A9_PARTY_RELAY_ENDPOINT:-unix:///run/dnf95/party-relay.sock}")
fi

WORLD_PATH="${S5A9_DISPLAY_WORLD_PATH:-/app/ext-resources/DisplayCompat.world.json}"
if [[ -f "${WORLD_PATH}" ]]; then
  ARGS+=(--display-world-path "${WORLD_PATH}")
fi

# Note: S5A9_GM_TOKEN, S5A9_REGISTRATION_PORT, S5A9_REGISTRATION_CERTIFICATE,
# and S5A9_MARIADB_CONNECTION are read directly from process environment by DfoServer.
exec dotnet /app/DfoServer.dll "${ARGS[@]}" "$@"
