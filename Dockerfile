# syntax=docker/dockerfile:1

# Stage 1: Build .NET 10 server, verify compile-time Roslyn ArchitectureCheck, and publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS dotnet-build
WORKDIR /src

COPY global.json ServerS5A9.slnx ./
COPY Server/DfoServer/DfoServer.csproj Server/DfoServer/
COPY Tools/PvfLib/PvfLib.csproj Tools/PvfLib/
COPY Tools/ArchitectureCheck/ArchitectureCheck.csproj Tools/ArchitectureCheck/

RUN dotnet restore ServerS5A9.slnx

COPY start-server.bat start-server.sh ./
COPY Server/ Server/
COPY Tools/PvfLib/ Tools/PvfLib/
COPY Tools/ArchitectureCheck/ Tools/ArchitectureCheck/

RUN dotnet build ServerS5A9.slnx -c Release --no-restore \
 && dotnet run --project Tools/ArchitectureCheck/ArchitectureCheck.csproj -c Release --no-build \
 && dotnet publish Server/DfoServer/DfoServer.csproj -c Release --no-restore -o /app/publish

# Stage 2: Build zero-GC Rust UDP PartyRelay sidecar
FROM rust:1-bookworm AS rust-build
WORKDIR /src/Tools/PartyRelaySidecar

COPY Tools/PartyRelaySidecar/Cargo.toml Tools/PartyRelaySidecar/Cargo.lock ./
COPY Tools/PartyRelaySidecar/src/ src/

RUN cargo build --release --locked

# Stage 3: Minimal non-root ASP.NET Core 10 runtime + Rust sidecar binary
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

ENV DOTNET_EnableDiagnostics=0 \
    ASPNETCORE_ENVIRONMENT=Production

WORKDIR /app

COPY --from=dotnet-build /app/publish/ /app/
COPY --from=rust-build /src/Tools/PartyRelaySidecar/target/release/dnf95-party-relay /usr/local/bin/dnf95-party-relay
COPY docker/entrypoint.sh /usr/local/bin/servers5a9-entrypoint.sh

RUN chmod 0755 /usr/local/bin/dnf95-party-relay /usr/local/bin/servers5a9-entrypoint.sh \
 && mkdir -p /app/data /app/logs /app/ext-resources /run/dnf95 \
 && chown -R app:app /app /run/dnf95

USER app

EXPOSE 23100/tcp 23101/tcp 23106/tcp

ENTRYPOINT ["/usr/local/bin/servers5a9-entrypoint.sh"]
