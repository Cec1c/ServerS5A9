@echo off
setlocal EnableExtensions DisableDelayedExpansion

rem ServerS5A9 non-Docker local / bare-metal launcher (aligned with Docker mainline).
rem Default storage: MariaDB 10.11+ (set S5A9_STORAGE_PROVIDER=Sqlite for solo local trial only).

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"

if not defined S5A9_DOTNET set "S5A9_DOTNET=dotnet"
if not defined S5A9_BUILD_CONFIG set "S5A9_BUILD_CONFIG=Release"

rem Resolve server binary / DLL (prefers Release build; auto-builds from repo if missing)
set "RUNNER_KIND="
set "RUNNER_PATH="
if exist "%ROOT%\DfoServer.exe" (
  set "RUNNER_KIND=exe"
  set "RUNNER_PATH=%ROOT%\DfoServer.exe"
)
if not defined RUNNER_PATH if exist "%ROOT%\DfoServer.dll" (
  set "RUNNER_KIND=dll"
  set "RUNNER_PATH=%ROOT%\DfoServer.dll"
)
if not defined RUNNER_PATH if exist "%ROOT%\Server\DfoServer\bin\%S5A9_BUILD_CONFIG%\net10.0\DfoServer.dll" (
  set "RUNNER_KIND=dll"
  set "RUNNER_PATH=%ROOT%\Server\DfoServer\bin\%S5A9_BUILD_CONFIG%\net10.0\DfoServer.dll"
)
if not defined RUNNER_PATH if exist "%ROOT%\dist\win-x64\DfoServer.exe" (
  set "RUNNER_KIND=exe"
  set "RUNNER_PATH=%ROOT%\dist\win-x64\DfoServer.exe"
)
if not defined RUNNER_PATH if exist "%ROOT%\ServerS5A9.slnx" (
  where "%S5A9_DOTNET%" >nul 2>&1
  if errorlevel 1 if not exist "%S5A9_DOTNET%" (
    echo [ERROR] .NET 10 SDK ^("%S5A9_DOTNET%"^) was not found on PATH.
    echo [ERROR] Install .NET 10 SDK ^(https://dotnet.microsoft.com/download/dotnet/10.0^) or set S5A9_DOTNET.
    exit /b 1
  )
  echo [INFO] DfoServer ^(%S5A9_BUILD_CONFIG%^) not built yet; running: "%S5A9_DOTNET%" build ServerS5A9.slnx -c %S5A9_BUILD_CONFIG%
  "%S5A9_DOTNET%" build "%ROOT%\ServerS5A9.slnx" -c "%S5A9_BUILD_CONFIG%"
  if errorlevel 1 exit /b 1
  if exist "%ROOT%\Server\DfoServer\bin\%S5A9_BUILD_CONFIG%\net10.0\DfoServer.dll" (
    set "RUNNER_KIND=dll"
    set "RUNNER_PATH=%ROOT%\Server\DfoServer\bin\%S5A9_BUILD_CONFIG%\net10.0\DfoServer.dll"
  )
)
if not defined RUNNER_PATH (
  echo [ERROR] DfoServer was not found.
  echo [ERROR] Build first: dotnet build ServerS5A9.slnx -c %S5A9_BUILD_CONFIG%
  exit /b 1
)

rem Pass through diagnostic / self-test / help commands directly without injecting serve defaults
set "FIRST_ARG=%~1"
if not defined FIRST_ARG goto :after_passthrough
if /I "%FIRST_ARG%"=="--help" goto :run_passthrough
if /I "%FIRST_ARG%"=="-h" goto :run_passthrough
if /I "%FIRST_ARG:~0,10%"=="--selftest" goto :run_passthrough
if /I "%FIRST_ARG:~0,7%"=="--scan-" goto :run_passthrough
if /I "%FIRST_ARG:~0,6%"=="--pvf-" goto :run_passthrough
if /I "%FIRST_ARG:~0,9%"=="--inspect" goto :run_passthrough
if /I "%FIRST_ARG%"=="--anton-probe" goto :run_passthrough
if /I "%FIRST_ARG%"=="--gm" goto :run_passthrough
if /I "%FIRST_ARG:~0,10%"=="--prepare-" goto :run_passthrough
if /I "%FIRST_ARG%"=="--import-characters" goto :run_passthrough
if /I "%FIRST_ARG%"=="--hosted-eligibility-fake-host" goto :run_passthrough
:after_passthrough

rem Resolve Script.pvf (unless caller explicitly supplied --pvf-path)
set "USER_HAS_PVF=0"
call :check_flag "--pvf-path" USER_HAS_PVF %*
set "PVF_PATH="
if "%USER_HAS_PVF%"=="0" (
  if defined S5A9_PVF_PATH set "PVF_PATH=%S5A9_PVF_PATH%"
  if not defined PVF_PATH if exist "%ROOT%\runtime\resources\Script.pvf" set "PVF_PATH=%ROOT%\runtime\resources\Script.pvf"
  if not defined PVF_PATH if exist "%ROOT%\Script.pvf" set "PVF_PATH=%ROOT%\Script.pvf"
  if not defined PVF_PATH if exist "%ROOT%\Data\Pvf\Script.pvf" set "PVF_PATH=%ROOT%\Data\Pvf\Script.pvf"
)
if "%USER_HAS_PVF%"=="0" (
  if not defined PVF_PATH goto :pvf_missing
  if not exist "%PVF_PATH%" goto :pvf_missing
)
goto :pvf_ok

:pvf_missing
echo [ERROR] Script.pvf was not found.
if defined S5A9_PVF_PATH echo [ERROR] S5A9_PVF_PATH points to a missing file: %S5A9_PVF_PATH%
echo [ERROR] Place your client-matched Script.pvf at one of:
echo         - %ROOT%\runtime\resources\Script.pvf
echo         - %ROOT%\Script.pvf
echo         Or set S5A9_PVF_PATH before running start-server.bat.
exit /b 1

:pvf_ok
rem Storage backend (default MariaDb; optional Sqlite solo trial fallback)
set "STORAGE_PROVIDER=%S5A9_STORAGE_PROVIDER%"
if not defined STORAGE_PROVIDER set "STORAGE_PROVIDER=MariaDb"
if /I not "%STORAGE_PROVIDER%"=="MariaDb" if /I not "%STORAGE_PROVIDER%"=="Sqlite" (
  echo [ERROR] S5A9_STORAGE_PROVIDER must be MariaDb or Sqlite ^(got: %STORAGE_PROVIDER%^).
  exit /b 1
)
if /I "%STORAGE_PROVIDER%"=="MariaDb" set "STORAGE_PROVIDER=MariaDb"
if /I "%STORAGE_PROVIDER%"=="Sqlite" set "STORAGE_PROVIDER=Sqlite"

set "USER_HAS_STORAGE=0"
call :check_flag "--storage-provider" USER_HAS_STORAGE %*
set "USER_HAS_CS=0"
call :check_flag "--mariadb-connection-string" USER_HAS_CS %*

if "%STORAGE_PROVIDER%"=="MariaDb" if "%USER_HAS_STORAGE%"=="0" if "%USER_HAS_CS%"=="0" if not defined S5A9_MARIADB_CONNECTION (
  call :build_mariadb_env
  if errorlevel 1 exit /b 1
)

rem Runtime data, log, and resources directories
if exist "%ROOT%\ServerS5A9.slnx" (
  if "%STORAGE_PROVIDER%"=="Sqlite" (
    set "DEFAULT_DATA_DIR=%ROOT%\runtime\sqlite-data"
  ) else (
    set "DEFAULT_DATA_DIR=%ROOT%\runtime\data"
  )
  set "DEFAULT_LOG_DIR=%ROOT%\runtime\logs"
  set "DEFAULT_RESOURCES_DIR=%ROOT%\Server\DfoServer\Resources"
) else (
  if "%STORAGE_PROVIDER%"=="Sqlite" (
    set "DEFAULT_DATA_DIR=%ROOT%\sqlite-data"
  ) else (
    set "DEFAULT_DATA_DIR=%ROOT%\data"
  )
  set "DEFAULT_LOG_DIR=%ROOT%\logs"
  set "DEFAULT_RESOURCES_DIR=%ROOT%\Resources"
)

set "DATA_DIR=%S5A9_DATA_DIR%"
if not defined DATA_DIR set "DATA_DIR=%DEFAULT_DATA_DIR%"
set "LOG_DIR=%S5A9_LOG_DIR%"
if not defined LOG_DIR set "LOG_DIR=%DEFAULT_LOG_DIR%"
set "RESOURCES_DIR=%S5A9_RESOURCES_DIR%"
if not defined RESOURCES_DIR set "RESOURCES_DIR=%DEFAULT_RESOURCES_DIR%"

if not exist "%DATA_DIR%" mkdir "%DATA_DIR%"
if not exist "%LOG_DIR%" mkdir "%LOG_DIR%"

set "SERVER_IP=%S5A9_SERVER_IP%"
if not defined SERVER_IP set "SERVER_IP=127.0.0.1"
set "LISTEN_IP=%S5A9_LISTEN_IP%"
if not defined LISTEN_IP (
  if "%SERVER_IP%"=="127.0.0.1" (
    set "LISTEN_IP=127.0.0.1"
  ) else (
    set "LISTEN_IP=0.0.0.0"
  )
)

set "CHANNEL_PORT=%S5A9_CHANNEL_PORT%"
if not defined CHANNEL_PORT set "CHANNEL_PORT=23100"
set "GAME_PORT=%S5A9_GAME_PORT%"
if not defined GAME_PORT set "GAME_PORT=23101"
set "NATIVE_PORT=%S5A9_NATIVE_PORT%"
if not defined NATIVE_PORT set "NATIVE_PORT=23106"
set "CHANNEL_ENTRY_BASE=%S5A9_CHANNEL_ENTRY_PORT_BASE%"
if not defined CHANNEL_ENTRY_BASE set "CHANNEL_ENTRY_BASE=23300"
set "RECHARGE_WEB_PORT=%S5A9_RECHARGE_WEB_PORT%"
if not defined RECHARGE_WEB_PORT set "RECHARGE_WEB_PORT=23104"
set "GM_PORT=%S5A9_GM_PORT%"
if not defined GM_PORT set "GM_PORT=0"
set "GM_WEB_PORT=%S5A9_GM_WEB_PORT%"
if not defined GM_WEB_PORT set "GM_WEB_PORT=0"
set "REGISTRATION_PORT=%S5A9_REGISTRATION_PORT%"
if not defined REGISTRATION_PORT set "REGISTRATION_PORT=0"
set "AUTO_REGISTER=%S5A9_AUTO_REGISTER%"
if not defined AUTO_REGISTER set "AUTO_REGISTER=On"
set "FILE_LOGS=%S5A9_FILE_LOGS%"
if not defined FILE_LOGS set "FILE_LOGS=On"
set "PARTY_RELAY=%S5A9_PARTY_RELAY%"
if not defined PARTY_RELAY set "PARTY_RELAY=On"
set "PARTY_RELAY_MODE=%S5A9_PARTY_RELAY_MODE%"
if not defined PARTY_RELAY_MODE set "PARTY_RELAY_MODE=InProcess"
set "PARTY_RELAY_BASE_PORT=%S5A9_PARTY_RELAY_BASE_PORT%"
if not defined PARTY_RELAY_BASE_PORT set "PARTY_RELAY_BASE_PORT=30000"
set "PARTY_RELAY_POOL=%S5A9_PARTY_RELAY_POOL%"
if not defined PARTY_RELAY_POOL set "PARTY_RELAY_POOL=64"
set "PARTY_RELAY_REBIND_TIMEOUT=%S5A9_PARTY_RELAY_REBIND_TIMEOUT%"
if not defined PARTY_RELAY_REBIND_TIMEOUT set "PARTY_RELAY_REBIND_TIMEOUT=60"
set "SCHEMA_CHECK=%S5A9_MARIADB_SCHEMA_CHECK%"
if not defined SCHEMA_CHECK set "SCHEMA_CHECK=AutoInit"

set "ARGS="
call :add_default "--server-ip" "%SERVER_IP%" %*
call :add_default "--listen-ip" "%LISTEN_IP%" %*
call :add_default "--channel-port" "%CHANNEL_PORT%" %*
call :add_default "--game-port" "%GAME_PORT%" %*
call :add_default "--native-port" "%NATIVE_PORT%" %*
call :add_default "--channel-entry-port-base" "%CHANNEL_ENTRY_BASE%" %*
call :add_default "--recharge-web-port" "%RECHARGE_WEB_PORT%" %*
call :add_default "--gm-port" "%GM_PORT%" %*
call :add_default "--gm-web-port" "%GM_WEB_PORT%" %*
call :add_default "--auto-register" "%AUTO_REGISTER%" %*
call :add_default "--file-logs" "%FILE_LOGS%" %*
call :add_default "--storage-provider" "%STORAGE_PROVIDER%" %*
call :add_default "--data-dir" "%DATA_DIR%" %*
call :add_default "--log-dir" "%LOG_DIR%" %*
call :add_default "--party-relay" "%PARTY_RELAY%" %*
call :add_default "--party-relay-mode" "%PARTY_RELAY_MODE%" %*
call :add_default "--party-relay-base-port" "%PARTY_RELAY_BASE_PORT%" %*
call :add_default "--party-relay-pool" "%PARTY_RELAY_POOL%" %*
call :add_default "--party-relay-rebind-timeout" "%PARTY_RELAY_REBIND_TIMEOUT%" %*

if "%USER_HAS_PVF%"=="0" call :add_default "--pvf-path" "%PVF_PATH%" %*
if exist "%RESOURCES_DIR%" call :add_default "--resources-dir" "%RESOURCES_DIR%" %*
if "%STORAGE_PROVIDER%"=="MariaDb" if "%USER_HAS_STORAGE%"=="0" call :add_default "--mariadb-schema-check" "%SCHEMA_CHECK%" %*
if not "%REGISTRATION_PORT%"=="0" call :add_default "--registration-port" "%REGISTRATION_PORT%" %*
if defined S5A9_PUBLIC_ADDRESS call :add_default "--public-address" "%S5A9_PUBLIC_ADDRESS%" %*
if /I "%PARTY_RELAY_MODE%"=="Sidecar" if not defined S5A9_PARTY_RELAY_ENDPOINT set "S5A9_PARTY_RELAY_ENDPOINT=http://127.0.0.1:29999"
if /I "%PARTY_RELAY_MODE%"=="Sidecar" call :add_default "--party-relay-endpoint" "%S5A9_PARTY_RELAY_ENDPOINT%" %*

rem Auto-detect sibling DisplayCompat.world.json alongside Script.pvf (or explicit env var)
set "USER_HAS_WORLD=0"
call :check_flag "--display-world-path" USER_HAS_WORLD %*
set "WORLD_PATH=%S5A9_DISPLAY_WORLD_PATH%"
if "%USER_HAS_WORLD%"=="0" if not defined WORLD_PATH if defined PVF_PATH (
  for %%F in ("%PVF_PATH%") do (
    if exist "%%~dpFDisplayCompat.world.json" set "WORLD_PATH=%%~dpFDisplayCompat.world.json"
  )
)
if "%USER_HAS_WORLD%"=="0" if defined WORLD_PATH if exist "%WORLD_PATH%" (
  call :add_default "--display-world-path" "%WORLD_PATH%" %*
)

set "USER_HAS_GM_WEB=0"
call :check_flag "--gm-web-port" USER_HAS_GM_WEB %*

echo ============================================================
echo  ServerS5A9 ^(Non-Docker Bare-Metal Launcher^)
echo ------------------------------------------------------------
echo  Binary      : %RUNNER_PATH%
echo  Storage     : %STORAGE_PROVIDER%
if "%STORAGE_PROVIDER%"=="Sqlite" (
  echo  [WARN] SQLite is archived for solo local trial only; use MariaDB 10.11+ for multiplayer.
)
echo  Address     : listen=%LISTEN_IP%, advertised=%SERVER_IP%
echo  Game Ports  : channel=%CHANNEL_PORT%, game=%GAME_PORT%, native=%NATIVE_PORT%, entries=%CHANNEL_ENTRY_BASE%+
echo  Client Web  : http://%LISTEN_IP%:%RECHARGE_WEB_PORT% ^(recharge/client page^)
if "%USER_HAS_GM_WEB%"=="1" (
  echo  GM API      : configured via CLI --gm-web-port ^(use Cec1c/PurpleMagic for Web UI^)
) else if not "%GM_WEB_PORT%"=="0" (
  echo  GM API      : http://%LISTEN_IP%:%GM_WEB_PORT%/api/admin/v1/meta ^(use Cec1c/PurpleMagic for Web UI^)
) else (
  echo  GM API      : disabled ^(set S5A9_GM_WEB_PORT=23103 + S5A9_GM_TOKEN to enable^)
)
echo  Auto-Reg    : %AUTO_REGISTER% ^| File Logs / Audit: %FILE_LOGS%
if defined PVF_PATH (
  echo  Script.pvf  : %PVF_PATH%
) else (
  echo  Script.pvf  : ^(from CLI --pvf-path^)
)
echo  Data / Logs : %DATA_DIR% ^| %LOG_DIR%
echo ============================================================

rem Note: S5A9_GM_TOKEN, S5A9_REGISTRATION_CERTIFICATE, and S5A9_MARIADB_CONNECTION
rem are read directly from process environment by DfoServer.
if "%RUNNER_KIND%"=="exe" (
  "%RUNNER_PATH%" %ARGS% %*
  exit /b %ERRORLEVEL%
)
"%S5A9_DOTNET%" "%RUNNER_PATH%" %ARGS% %*
exit /b %ERRORLEVEL%

:run_passthrough
if "%RUNNER_KIND%"=="exe" (
  "%RUNNER_PATH%" %*
  exit /b %ERRORLEVEL%
)
"%S5A9_DOTNET%" "%RUNNER_PATH%" %*
exit /b %ERRORLEVEL%

:build_mariadb_env
set "DB_HOST=%S5A9_DB_HOST%"
if not defined DB_HOST set "DB_HOST=%MARIADB_HOST%"
if not defined DB_HOST set "DB_HOST=127.0.0.1"
set "DB_PORT=%S5A9_DB_PORT%"
if not defined DB_PORT set "DB_PORT=%MARIADB_PORT%"
if not defined DB_PORT set "DB_PORT=3306"
set "DB_NAME=%S5A9_DB_NAME%"
if not defined DB_NAME set "DB_NAME=%MARIADB_DATABASE%"
if not defined DB_NAME set "DB_NAME=dnf95"
set "DB_USER=%S5A9_DB_USER%"
if not defined DB_USER set "DB_USER=%MARIADB_USER%"
if not defined DB_USER set "DB_USER=dnf95"
set "DB_PASS=%S5A9_DB_PASSWORD%"
if not defined DB_PASS set "DB_PASS=%MARIADB_PASSWORD%"
if not defined DB_PASS (
  echo [ERROR] MariaDB credentials are required when S5A9_STORAGE_PROVIDER=MariaDb.
  echo         Recommended ^(MariaDB 10.11+^):
  echo           set "S5A9_DB_PASSWORD=<your-db-password>"
  echo           rem optional: S5A9_DB_HOST=127.0.0.1 S5A9_DB_PORT=3306 S5A9_DB_NAME=dnf95 S5A9_DB_USER=dnf95
  echo           rem or set "S5A9_MARIADB_CONNECTION=Server=127.0.0.1;Port=3306;Database=dnf95;Uid=dnf95;Pwd=<DB_PASSWORD>;"
  echo         Solo local trial without MariaDB ^(archived, unmaintained^):
  echo           set "S5A9_STORAGE_PROVIDER=Sqlite" ^&^& start-server.bat
  exit /b 1
)
rem Pass via environment variable only; never expose password in process argv or stdout
set "S5A9_MARIADB_CONNECTION=Server=%DB_HOST%;Port=%DB_PORT%;Database=%DB_NAME%;Uid=%DB_USER%;Pwd=%DB_PASS%;"
exit /b 0

:check_flag
set "_CF_TARGET=%~1"
set "_CF_VAR=%~2"
set "%_CF_VAR%=0"
shift
shift
:check_flag_loop
if "%~1"=="" exit /b 0
if "%~1"=="%_CF_TARGET%" (
  set "%_CF_VAR%=1"
  exit /b 0
)
shift
goto :check_flag_loop

:add_default
set "_AD_FLAG=%~1"
set "_AD_VAL=%~2"
shift
shift
:add_default_loop
if "%~1"=="" goto :add_default_append
if "%~1"=="%_AD_FLAG%" exit /b 0
shift
goto :add_default_loop
:add_default_append
set "ARGS=%ARGS% %_AD_FLAG% "%_AD_VAL%""
exit /b 0
