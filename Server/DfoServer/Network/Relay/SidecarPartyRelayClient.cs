using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DfoServer.Game.Party;
using DfoServer.Infrastructure;

namespace DfoServer.Network.Relay;

// 外部 Rust 组队 UDP 中继边车控制面客户端：
// - Linux 默认经 Unix Domain Socket (unix:///run/dnf95/party-relay.sock) 通信，Windows/自测支持 http://127.0.0.1:<port>；
// - 本地保存轻量影子状态，当边车进程崩溃并由 systemd 自动拉起（epoch 变化）时自动通过 /v1/sync 重建全部成员与组路由；
// - 数据面日志事件与每分钟统计通过 /v1/events/drain 与 /v1/stats/flush 回写到既有 ServerLog，保持监控与回归测试完全兼容。
internal sealed class SidecarPartyRelayClient : IPartyRelay
{
    const int StatsIntervalSeconds = 60;
    const int EventDrainIntervalMilliseconds = 250;
    const int StartupHandshakeTimeoutMilliseconds = 3000;
    const byte RelayNat = 1;
    const uint RelayMtu = 512;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    readonly ServerLog log;
    readonly HttpClient http;
    readonly string endpointDisplay;
    readonly IPAddress? configuredPublicAddress;
    readonly TimeSpan controlTimeout;
    readonly object shadowGate = new();
    readonly Dictionary<ushort, string> shadowPeers = [];
    readonly Dictionary<PartyRelayGroup, ShadowGroup> shadowGroups = [];
    readonly Timer statsTimer;
    readonly Timer eventDrainTimer;
    string currentEpoch;
    int syncing;
    int draining;
    int disposed;

    public int BasePort { get; }
    public int PoolSize { get; }
    public int BoundPorts { get; }
    public string Describe => $"UDP {BasePort}-{BasePort + PoolSize - 1} bound={BoundPorts}/{PoolSize}" +
        (configuredPublicAddress is null ? "" : " public=" + configuredPublicAddress) +
        $" mode=sidecar({endpointDisplay})";

    internal static string DefaultEndpoint =>
        OperatingSystem.IsLinux() ? "unix:///run/dnf95/party-relay.sock" : "http://127.0.0.1:29999";

    internal static SidecarPartyRelayClient? Start(ServerOptions options, ServerLog log)
    {
        string endpoint = string.IsNullOrWhiteSpace(options.PartyRelayEndpoint)
            ? DefaultEndpoint
            : options.PartyRelayEndpoint.Trim();
        var configuredPublic = ConfiguredPublicAddress(options);
        var timeout = TimeSpan.FromMilliseconds(options.PartyRelayControlTimeoutMs);
        HttpClient? http = null;
        try
        {
            http = CreateHttpClient(endpoint, out string display);
            HealthResponse? health = WaitForHealth(http, timeout);
            if (health is null || health.BoundPorts <= 0)
            {
                log.Write("party_relay_bound", new
                {
                    State = "unavailable",
                    Mode = "sidecar",
                    Endpoint = display,
                    BasePort = options.PartyRelayBasePort,
                    PoolSize = options.PartyRelayPoolSize,
                    Bound = health?.BoundPorts ?? 0,
                    PublicAddress = configuredPublic?.ToString(),
                    Reason = health is null ? "sidecar-unreachable" : "no-bound-ports"
                });
                http.Dispose();
                return null;
            }
            var client = new SidecarPartyRelayClient(log, http, display, configuredPublic, timeout, health);
            log.Write("party_relay_bound", new
            {
                State = health.BoundPorts >= health.PoolSize ? "bound" : "partial",
                Mode = "sidecar",
                Endpoint = display,
                Epoch = health.Epoch,
                BasePort = health.BasePort,
                PoolSize = health.PoolSize,
                Bound = health.BoundPorts,
                Address = health.BindAddress ?? "0.0.0.0",
                PublicAddress = (configuredPublic?.ToString()) ?? health.PublicAddress
            });
            return client;
        }
        catch (Exception error)
        {
            http?.Dispose();
            log.Write("party_relay_bound", new
            {
                State = "unavailable",
                Mode = "sidecar",
                Endpoint = endpoint,
                BasePort = options.PartyRelayBasePort,
                PoolSize = options.PartyRelayPoolSize,
                Bound = 0,
                PublicAddress = configuredPublic?.ToString(),
                Reason = error.Message
            });
            return null;
        }
    }

    SidecarPartyRelayClient(ServerLog log, HttpClient http, string endpointDisplay, IPAddress? configuredPublicAddress,
        TimeSpan controlTimeout, HealthResponse health)
    {
        this.log = log;
        this.http = http;
        this.endpointDisplay = endpointDisplay;
        this.configuredPublicAddress = configuredPublicAddress ??
            (!string.IsNullOrWhiteSpace(health.PublicAddress) && IPAddress.TryParse(health.PublicAddress, out var parsed)
                && parsed.AddressFamily == AddressFamily.InterNetwork ? parsed : null);
        this.controlTimeout = controlTimeout;
        BasePort = health.BasePort;
        PoolSize = health.PoolSize;
        BoundPorts = health.BoundPorts;
        currentEpoch = health.Epoch ?? "";
        eventDrainTimer = new Timer(_ => DrainEventsSafe(), null,
            TimeSpan.FromMilliseconds(EventDrainIntervalMilliseconds),
            TimeSpan.FromMilliseconds(EventDrainIntervalMilliseconds));
        statsTimer = new Timer(_ => FlushStats(), null,
            TimeSpan.FromSeconds(StatsIntervalSeconds),
            TimeSpan.FromSeconds(StatsIntervalSeconds));
    }

    public void Observe(ushort actor, IPAddress peer)
    {
        if (actor == 0 || Volatile.Read(ref disposed) != 0 || Normalize(peer) is not { } address) return;
        string ipText = address.ToString();
        lock (shadowGate) shadowPeers[actor] = ipText;

        var response = PostSync<ObserveRequest, EpochResponse>("/v1/observe", new ObserveRequest(actor, ipText));
        if (response is not null)
            HandleEpoch(response.Epoch);
    }

    public PartyEndpointRow[] Rewrite(PartyRelayGroup group, PartyEndpointRow[] rows, IPAddress? connectionAddress) =>
        RewriteCore(group, recipientActor: 0, rows, connectionAddress);

    public PartyEndpointRow[] Rewrite(PartyRelayGroup group, ushort recipientActor, PartyEndpointRow[] rows, IPAddress? connectionAddress) =>
        RewriteCore(group, recipientActor, rows, connectionAddress);

    PartyEndpointRow[] RewriteCore(PartyRelayGroup group, ushort recipientActor, PartyEndpointRow[] rows, IPAddress? connectionAddress)
    {
        if (rows.Length == 0 || Volatile.Read(ref disposed) != 0) return rows;
        if (rows.All(row => row.Endpoint is null)) return rows;
        if (Normalize(configuredPublicAddress ?? connectionAddress) is not { } serverAddress) return rows;

        string serverIp = serverAddress.ToString();
        var members = rows
            .Where(row => row.Endpoint is not null)
            .Select(row => new MemberSpec(row.Actor, row.Endpoint!.Port))
            .ToArray();

        UpdateShadowGroup(group, recipientActor, serverIp, members);

        var request = new RewriteRequest(ScopeName(group.Scope), group.Id, recipientActor, serverIp, members);
        var response = PostSync<RewriteRequest, RewriteResponse>("/v1/rewrite", request);
        if (response is null) return rows;

        if (HandleEpoch(response.Epoch))
        {
            // 边车刚刚重启并完成影子同步，补发一次 Rewrite 获取最新端口分配。
            response = PostSync<RewriteRequest, RewriteResponse>("/v1/rewrite", request) ?? response;
        }

        EmitInlineEvents(response.Events);
        if (!response.Allocated || response.Assignments is null || response.Assignments.Length == 0)
            return rows;

        uint raw = Raw(serverAddress);
        var map = new Dictionary<ushort, ushort>(response.Assignments.Length);
        foreach (var item in response.Assignments)
            map[item.Actor] = item.RelayPort;

        var result = new PartyEndpointRow[rows.Length];
        Array.Copy(rows, result, rows.Length);
        for (int index = 0; index < result.Length; index++)
        {
            var row = result[index];
            if (row.Endpoint is null) continue;
            if (!map.TryGetValue(row.Actor, out ushort relayPort) || relayPort == 0) continue;
            result[index] = row with
            {
                Endpoint = new PartyEndpoint(RelayNat, raw, raw, relayPort, RelayMtu)
            };
        }
        return result;
    }

    public void Release(PartyRelayGroup group, IReadOnlyList<ushort> actors)
    {
        if (actors.Count == 0 || Volatile.Read(ref disposed) != 0) return;
        ushort[] actorArray = [.. actors];
        lock (shadowGate)
        {
            if (shadowGroups.TryGetValue(group, out var shadow))
            {
                foreach (ushort actor in actorArray) shadow.Members.Remove(actor);
                if (shadow.Members.Count == 0 || (shadow.PreferDirected && shadow.Members.Count < 2))
                    shadowGroups.Remove(group);
            }
        }
        var response = PostSync<ReleaseRequest, EpochResponse>("/v1/release",
            new ReleaseRequest(ScopeName(group.Scope), group.Id, actorArray));
        if (response is not null)
            HandleEpoch(response.Epoch);
    }

    public void Release(PartyRelayGroup group, ushort actor) => Release(group, [actor]);

    public void FlushStats()
    {
        if (Volatile.Read(ref disposed) != 0) return;
        DrainEventsSafe();
        var response = PostSync<EmptyRequest, FlushStatsResponse>("/v1/stats/flush", new EmptyRequest());
        if (response is null) return;
        HandleEpoch(response.Epoch);
        if (response.Stats.ValueKind == JsonValueKind.Object)
            log.Write("party_relay_stats", response.Stats);
        if (response.Forward is not null)
            foreach (var item in response.Forward)
                log.Write("party_relay_forward", item);
        if (response.Drop is not null)
            foreach (var item in response.Drop)
                log.Write("party_relay_drop", item);
    }

    // 仅供测试驱动验证重启同步或主动事件拉取使用。
    internal void DrainEventsNow() => DrainEventsSafe();

    internal void AdvanceTestClock(TimeSpan elapsed)
    {
        if (Volatile.Read(ref disposed) != 0) return;
        _ = PostSync<AdvanceClockRequest, EpochResponse>("/v1/test/advance-clock",
            new AdvanceClockRequest(elapsed.TotalSeconds));
    }

    internal HealthResponse? QueryHealth() => GetSync<HealthResponse>("/v1/health");

    void UpdateShadowGroup(PartyRelayGroup group, ushort recipientActor, string serverIp, MemberSpec[] members)
    {
        lock (shadowGate)
        {
            if (!shadowGroups.TryGetValue(group, out var shadow))
            {
                shadow = new ShadowGroup(group);
                shadowGroups.Add(group, shadow);
            }
            shadow.ServerIp = serverIp;
            if (recipientActor != 0) shadow.PreferDirected = true;
            foreach (var member in members)
                shadow.Members[member.Actor] = member.ReportedPort;
        }
    }

    bool HandleEpoch(string? reportedEpoch)
    {
        if (string.IsNullOrWhiteSpace(reportedEpoch)) return false;
        lock (shadowGate)
        {
            if (string.Equals(currentEpoch, reportedEpoch, StringComparison.Ordinal)) return false;
            currentEpoch = reportedEpoch;
        }
        SyncShadowState(reportedEpoch);
        return true;
    }

    void SyncShadowState(string newEpoch)
    {
        if (Interlocked.Exchange(ref syncing, 1) != 0) return;
        try
        {
            SyncRequest payload;
            lock (shadowGate)
            {
                var peers = shadowPeers.Select(kv => new ObserveRequest(kv.Key, kv.Value)).ToArray();
                var groups = shadowGroups.Values
                    .Where(g => g.Members.Count > 0)
                    .Select(g => new SyncGroupSpec(
                        ScopeName(g.Group.Scope),
                        g.Group.Id,
                        g.PreferDirected,
                        g.ServerIp,
                        g.Members.Select(m => new MemberSpec(m.Key, m.Value)).ToArray()))
                    .ToArray();
                payload = new SyncRequest(peers, groups);
            }
            var response = PostSync<SyncRequest, EpochResponse>("/v1/sync", payload);
            log.Write("party_relay_sidecar_synced", new
            {
                Endpoint = endpointDisplay,
                Epoch = newEpoch,
                Peers = payload.Peers.Length,
                Groups = payload.Groups.Length,
                Succeeded = response is not null
            });
        }
        finally
        {
            Volatile.Write(ref syncing, 0);
        }
    }

    void DrainEventsSafe()
    {
        if (Volatile.Read(ref disposed) != 0) return;
        if (Interlocked.Exchange(ref draining, 1) != 0) return;
        try
        {
            for (int batch = 0; batch < 8; batch++)
            {
                var response = PostSync<DrainEventsRequest, DrainEventsResponse>("/v1/events/drain", new DrainEventsRequest(256));
                if (response is null) return;
                HandleEpoch(response.Epoch);
                if (response.Events is null || response.Events.Length == 0) return;
                EmitInlineEvents(response.Events);
                if (response.Events.Length < 256) return;
            }
        }
        finally
        {
            Volatile.Write(ref draining, 0);
        }
    }

    void EmitInlineEvents(RelayEventEnvelope[]? events)
    {
        if (events is null || events.Length == 0) return;
        foreach (var item in events)
        {
            if (string.IsNullOrWhiteSpace(item.Kind)) continue;
            log.Write(item.Kind, item.Detail);
        }
    }

    TResponse? GetSync<TResponse>(string path) where TResponse : class
    {
        using var cts = new CancellationTokenSource(controlTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        try
        {
            using var response = http.Send(request, HttpCompletionOption.ResponseContentRead, cts.Token);
            if (!response.IsSuccessStatusCode) return null;
            using var stream = response.Content.ReadAsStream(cts.Token);
            return JsonSerializer.Deserialize<TResponse>(stream, JsonOptions);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or SocketException or JsonException)
        {
            return null;
        }
    }

    TResponse? PostSync<TRequest, TResponse>(string path, TRequest body) where TResponse : class
    {
        using var cts = new CancellationTokenSource(controlTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(body, JsonOptions);
        request.Content = new ByteArrayContent(jsonBytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        try
        {
            using var response = http.Send(request, HttpCompletionOption.ResponseContentRead, cts.Token);
            if (!response.IsSuccessStatusCode) return null;
            using var stream = response.Content.ReadAsStream(cts.Token);
            return JsonSerializer.Deserialize<TResponse>(stream, JsonOptions);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or SocketException or JsonException)
        {
            if (Volatile.Read(ref disposed) == 0 && path is "/v1/rewrite" or "/v1/observe" or "/v1/release")
            {
                log.Write("party_relay_sidecar_error", new
                {
                    Endpoint = endpointDisplay,
                    Path = path,
                    Error = error.GetType().Name,
                    Message = error.Message
                });
            }
            return null;
        }
    }

    static HealthResponse? WaitForHealth(HttpClient http, TimeSpan singleTimeout)
    {
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(StartupHandshakeTimeoutMilliseconds);
        while (true)
        {
            using var cts = new CancellationTokenSource(singleTimeout);
            using var req = new HttpRequestMessage(HttpMethod.Get, "/v1/health");
            try
            {
                using var resp = http.Send(req, HttpCompletionOption.ResponseContentRead, cts.Token);
                if (resp.IsSuccessStatusCode)
                {
                    using var stream = resp.Content.ReadAsStream(cts.Token);
                    var health = JsonSerializer.Deserialize<HealthResponse>(stream, JsonOptions);
                    if (health is not null) return health;
                }
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or SocketException or JsonException)
            {
            }
            if (DateTimeOffset.UtcNow >= deadline) return null;
            Thread.Sleep(100);
        }
    }

    static HttpClient CreateHttpClient(string endpoint, out string display)
    {
        if (endpoint.StartsWith("unix://", StringComparison.OrdinalIgnoreCase))
        {
            string socketPath = endpoint["unix://".Length..];
            if (string.IsNullOrWhiteSpace(socketPath))
                throw new InvalidDataException("unix:// 边车端点路径不能为空");
            display = "unix://" + socketPath;
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = Timeout.InfiniteTimeSpan,
                MaxConnectionsPerServer = 8,
                ConnectCallback = async (_, token) =>
                {
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    try
                    {
                        await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }
            };
            return new HttpClient(handler)
            {
                BaseAddress = new Uri("http://localhost"),
                Timeout = Timeout.InfiniteTimeSpan
            };
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp)
            throw new InvalidDataException("--party-relay-endpoint 必须为 unix://<path> 或 http://127.0.0.1:<port>");
        display = uri.GetLeftPart(UriPartial.Authority);
        var tcpHandler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = Timeout.InfiniteTimeSpan,
            MaxConnectionsPerServer = 8,
            UseProxy = false
        };
        return new HttpClient(tcpHandler)
        {
            BaseAddress = uri,
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    static IPAddress? ConfiguredPublicAddress(ServerOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicAddress) && IPAddress.TryParse(options.PublicAddress, out var configured) &&
            configured.AddressFamily == AddressFamily.InterNetwork) return configured;
        if (options.AdvertisedAddress != "connection" && IPAddress.TryParse(options.AdvertisedAddress, out var advertised) &&
            advertised.AddressFamily == AddressFamily.InterNetwork) return advertised;
        return null;
    }

    static IPAddress? Normalize(IPAddress? address)
    {
        if (address is null) return null;
        var value = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return value.AddressFamily == AddressFamily.InterNetwork ? value : null;
    }

    static uint Raw(IPAddress address) => BinaryPrimitives.ReadUInt32LittleEndian(address.GetAddressBytes());

    static string ScopeName(PartyRelayScope scope) => scope == PartyRelayScope.Arena ? "arena" : "party";

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        eventDrainTimer.Dispose();
        statsTimer.Dispose();
        http.Dispose();
    }

    sealed class ShadowGroup(PartyRelayGroup group)
    {
        public PartyRelayGroup Group { get; } = group;
        public bool PreferDirected { get; set; }
        public string ServerIp { get; set; } = "127.0.0.1";
        public Dictionary<ushort, ushort> Members { get; } = [];
    }

    internal sealed record HealthResponse(
        string? Epoch,
        int Pid,
        int BasePort,
        int PoolSize,
        int BoundPorts,
        string? BindAddress,
        string? PublicAddress,
        double UptimeSec);

    sealed record EmptyRequest;
    sealed record EpochResponse(string? Epoch);
    sealed record ObserveRequest(ushort Actor, string PeerIp);
    sealed record MemberSpec(ushort Actor, ushort ReportedPort);
    sealed record RewriteRequest(string Scope, ushort GroupId, ushort RecipientActor, string ServerIp, MemberSpec[] Members);
    sealed record AssignmentItem(ushort Actor, ushort RelayPort);
    sealed record RelayEventEnvelope(string Kind, JsonElement Detail);
    sealed record RewriteResponse(string? Epoch, bool Allocated, string? Mode, AssignmentItem[]? Assignments, RelayEventEnvelope[]? Events);
    sealed record ReleaseRequest(string Scope, ushort GroupId, ushort[] Actors);
    sealed record SyncGroupSpec(string Scope, ushort GroupId, bool PreferDirected, string ServerIp, MemberSpec[] Members);
    sealed record SyncRequest(ObserveRequest[] Peers, SyncGroupSpec[] Groups);
    sealed record DrainEventsRequest(int MaxCount);
    sealed record DrainEventsResponse(string? Epoch, RelayEventEnvelope[]? Events);
    sealed record FlushStatsResponse(string? Epoch, JsonElement Stats, JsonElement[]? Forward, JsonElement[]? Drop);
    sealed record AdvanceClockRequest(double Seconds);
}
