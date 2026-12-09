using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DfoServer.Game.Party;
using DfoServer.Infrastructure;
using DfoServer.Network.Relay;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

// Rust 独立边车进程 (dnf95-party-relay) 端到端集成测试：
// 1) ServerOptions CLI 参数解析（含 Sidecar 模式与放宽至 4096 的端口池上限）；
// 2) 3人队有向点对点腿、冷启动首包缓存补发、精准单播、热路径零全局锁指标、NAT 换端口平滑切换、离队不断流；
// 3) 共享端口模式超时重绑、陌生来源拒绝与 LRU 抢占日志；
// 4) 边车进程意外崩溃 (kill) 并拉起新进程后，C# 控制面自动检测 epoch 变化并触发 /v1/sync 恢复转发。
internal static class PartyRelaySidecarTests
{
    public static async Task RunAsync()
    {
        int before = Count;
        RunOptionsChecks();
        string? binary = LocateSidecarBinary();
        if (binary is null)
        {
            Console.WriteLine("SKIP PartyRelaySidecarTests (未找到 dnf95-party-relay 可执行文件)");
            return;
        }
        await RunDirectedAndMetricsAsync(binary);
        await RunSharedTimeoutAndLruAsync(binary);
        await RunCrashRecoverySyncAsync(binary);
        Console.WriteLine($"PASS {Count - before} Rust UDP PartyRelay 边车控制面/数据面/热路径指标与崩溃恢复断言");
    }

    static void RunOptionsChecks()
    {
        var loaded = ServerOptions.Load(DfoServer.Application.ServerCommand.Parse([
            "--party-relay", "On",
            "--party-relay-mode", "Sidecar",
            "--party-relay-endpoint", "http://127.0.0.1:29998",
            "--party-relay-control-timeout-ms", "350",
            "--party-relay-base-port", "30000",
            "--party-relay-pool", "1024"
        ]).Options);
        That(loaded.PartyRelayMode == PartyRelayMode.Sidecar, "CLI 正确解析 --party-relay-mode Sidecar");
        That(loaded.PartyRelayEndpoint == "http://127.0.0.1:29998", "CLI 正确解析 --party-relay-endpoint");
        That(loaded.PartyRelayControlTimeoutMs == 350, "CLI 正确解析 --party-relay-control-timeout-ms");
        That(loaded.PartyRelayPoolSize == 1024, "端口池上限已放宽支持 >256 (如 1024)");

        var unixLoaded = ServerOptions.Load(DfoServer.Application.ServerCommand.Parse([
            "--party-relay-mode", "Sidecar",
            "--party-relay-endpoint", "unix:///run/dnf95/party-relay.sock"
        ]).Options);
        That(unixLoaded.PartyRelayEndpoint == "unix:///run/dnf95/party-relay.sock", "CLI 支持 unix:// UDS 控制面端点");

        bool rejected = false;
        try { _ = ServerOptions.Load(new Dictionary<string, string> { ["--party-relay-pool"] = "4097" }); }
        catch (InvalidDataException) { rejected = true; }
        That(rejected, "超过 4096 上限的端口池配置被拒绝");
    }

    static async Task RunDirectedAndMetricsAsync(string binary)
    {
        using var fixture = new SidecarFixture(binary, poolSize: 12);
        var relay = fixture.Client;
        That(relay.BoundPorts == 12 && relay.Describe.Contains("mode=sidecar", StringComparison.Ordinal),
            "边车握手成功并正确上报绑定端口数与 mode=sidecar 描述");

        relay.Observe(10, IPAddress.Loopback);
        relay.Observe(20, IPAddress.Loopback);
        relay.Observe(30, IPAddress.Loopback);

        using var a = Client();
        using var b = Client();
        using var c = Client();
        var group = PartyRelayGroup.Party(88);
        PartyEndpointRow[] input = [Row(10, LocalPort(a)), Row(20, LocalPort(b)), Row(30, LocalPort(c))];
        var viewA = relay.Rewrite(group, 10, input, null);
        var viewB = relay.Rewrite(group, 20, input, null);
        var viewC = relay.Rewrite(group, 30, input, null);

        ushort portAB = EndpointOf(viewA.Single(r => r.Actor == 20)).Port;
        ushort portAC = EndpointOf(viewA.Single(r => r.Actor == 30)).Port;
        ushort portBA = EndpointOf(viewB.Single(r => r.Actor == 10)).Port;
        ushort portBC = EndpointOf(viewB.Single(r => r.Actor == 30)).Port;
        ushort portCA = EndpointOf(viewC.Single(r => r.Actor == 10)).Port;
        ushort portCB = EndpointOf(viewC.Single(r => r.Actor == 20)).Port;
        That(new[] { portAB, portAC, portBA, portBC, portCA, portCB }.Distinct().Count() == 6,
            "边车3人队有向中继分配6个互不相同的UDP端口");
        That(viewA.All(row => EndpointOf(row) is { Nat: 1, Mtu: 512 } ep &&
            ep.InnerAddress == Raw("203.0.113.7") && ep.OuterAddress == Raw("203.0.113.7")),
            "边车有向行统一覆写 Inner=Outer=serverIP, Nat=1, Mtu=512");

        // 冷启动首包缓存与立即可达补发
        Send(a, portAB, "sidecar-a-first");
        await Task.Delay(40);
        Send(b, portBA, "sidecar-b-first");
        var bGot = await ReceiveAsync(b, 1000);
        var aGot = await ReceiveAsync(a, 1000);
        That(bGot.Received && Encoding.UTF8.GetString(bGot.Data) == "sidecar-a-first" && bGot.Source?.Port == portBA,
            "边车冷启动首包在B发包后立即从 portBA 补发给B");
        That(aGot.Received && Encoding.UTF8.GetString(aGot.Data) == "sidecar-b-first" && aGot.Source?.Port == portAB,
            "边车将B的首包立即从 portAB 转发给A");

        // 连续多包触发零全局锁热路径，并验证不广播给无关队友 C
        Send(c, portCA, "c-to-a");
        Send(a, portAC, "a-to-c");
        _ = await ReceiveAsync(c, 500);
        _ = await ReceiveAsync(a, 500);

        for (int i = 0; i < 10; i++)
        {
            Send(a, portAB, "hot-" + i);
            var got = await ReceiveAsync(b, 1000);
            That(got.Received && Encoding.UTF8.GetString(got.Data) == "hot-" + i && got.Source?.Port == portBA,
                "边车热路径连续单播准确送达");
        }
        That(!(await ReceiveAsync(c, 120)).Received, "边车A->B单播绝不广播给无关队友C");

        // 校验 /v1/metrics 统计命中热路径
        var metrics = await fixture.GetMetricsAsync();
        That(metrics.GetProperty("hotPathHits").GetInt64() >= 10 &&
            metrics.GetProperty("rxPackets").GetInt64() >= 14 &&
            metrics.GetProperty("txPackets").GetInt64() >= 14,
            "边车 /v1/metrics 准确统计热路径命中数与收发包计数");

        // NAT 换源端口平滑切换 + C 离队后 A/B 不断流
        using var aMoved = Client();
        Send(aMoved, portAB, "sidecar-a-moved");
        var bMoved = await ReceiveAsync(b, 1000);
        That(bMoved.Received && Encoding.UTF8.GetString(bMoved.Data) == "sidecar-a-moved",
            "边车同IP NAT换源端口平滑切换零丢包");
        Send(b, portBA, "sidecar-b-reply");
        var aMovedGot = await ReceiveAsync(aMoved, 1000);
        That(aMovedGot.Received && Encoding.UTF8.GetString(aMovedGot.Data) == "sidecar-b-reply" && aMovedGot.Source?.Port == portAB,
            "边车立即将回包路由至新NAT源端口");

        relay.Release(group, 30);
        Send(aMoved, portAB, "after-c-left");
        var bStill = await ReceiveAsync(b, 1000);
        That(bStill.Received && Encoding.UTF8.GetString(bStill.Data) == "after-c-left",
            "边车队友离队仅回收离队腿，留存成员不断流");

        relay.FlushStats();
        var forwards = fixture.Events("party_relay_forward");
        var rebinds = fixture.Events("party_relay_rebind");
        That(forwards.Any(e => e.GetProperty("Group").GetString() == "party:88" && e.GetProperty("Forwarded").GetInt64() >= 14),
            "边车 FlushStats 统计事件兼容写入 ServerLog");
        That(rebinds.Any(e => e.GetProperty("Group").GetString() == "party:88" && e.GetProperty("Reason").GetString() == "directed-rebind"),
            "边车重绑事件通过 events/drain 兼容写入 ServerLog");
        relay.Release(group, [10, 20]);
    }

    static async Task RunSharedTimeoutAndLruAsync(string binary)
    {
        using var fixture = new SidecarFixture(binary, poolSize: 2, rebindSeconds: 60);
        var relay = fixture.Client;
        relay.Observe(1, IPAddress.Loopback);
        relay.Observe(2, IPAddress.Loopback);
        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(23);
        ushort shared = EndpointOf(relay.Rewrite(group, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null)[0]).Port;

        Send(a, shared, "a-learn");
        await Task.Delay(50);
        Send(b, shared, "b-learn");
        var bLearned = await ReceiveAsync(a, 1000);
        That(bLearned.Received && Encoding.UTF8.GetString(bLearned.Data) == "b-learn", "边车共享模式双向学习成功");

        // 全员学习未超时时拒绝第三端口
        using var intruder = Client();
        Send(intruder, shared, "intruder");
        await Task.Delay(60);
        relay.DrainEventsNow();
        That(fixture.Events("party_relay_bind_reject").Any(e => e.GetProperty("Reason").GetString() == "no-timeout"),
            "边车共享模式未超时拒绝第三端口并记 no-timeout");

        // 推进虚拟时钟 61s，B 保持活跃，A 换新端口允许重绑
        relay.AdvanceTestClock(TimeSpan.FromSeconds(61));
        Send(b, shared, "b-active");
        _ = await ReceiveAsync(a, 1000);

        using var a2 = Client();
        Send(a2, shared, "a-rebound");
        var rebound = await ReceiveAsync(b, 1000);
        That(rebound.Received && Encoding.UTF8.GetString(rebound.Data) == "a-rebound",
            "边车共享模式单人静默超时后允许新来源重绑");

        // LRU 抢占测试：占满 2 端口后新来第 3 队触发 party_relay_exhausted
        _ = relay.Rewrite(PartyRelayGroup.Party(24), [Row(3)], null);
        _ = relay.Rewrite(PartyRelayGroup.Party(23), [Row(1, LocalPort(a2)), Row(2, LocalPort(b))], null);
        _ = relay.Rewrite(PartyRelayGroup.Party(25), [Row(4)], null);
        relay.FlushStats();
        That(fixture.Events("party_relay_exhausted").Any(e =>
                e.GetProperty("Group").GetString() == "party:25" &&
                e.GetProperty("ReclaimedGroup").GetString() == "party:24"),
            "边车端口耗尽时整组 LRU 回收并上报 party_relay_exhausted");
    }

    static async Task RunCrashRecoverySyncAsync(string binary)
    {
        using var fixture = new SidecarFixture(binary, poolSize: 6);
        var relay = fixture.Client;
        relay.Observe(100, IPAddress.Loopback);
        relay.Observe(200, IPAddress.Loopback);

        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(77);
        PartyEndpointRow[] input = [Row(100, LocalPort(a)), Row(200, LocalPort(b))];
        var viewA1 = relay.Rewrite(group, 100, input, null);
        var viewB1 = relay.Rewrite(group, 200, input, null);
        string epochBefore = relay.QueryHealth()?.Epoch ?? "";
        That(epochBefore.Length > 0, "崩溃前获取到初始边车 epoch");

        // 模拟边车意外崩溃并由 systemd 重新拉起
        fixture.RestartSidecarProcess();
        string epochAfter = "";
        for (int attempt = 0; attempt < 30; attempt++)
        {
            if (relay.QueryHealth() is { Epoch: { Length: > 0 } ep } && ep != epochBefore)
            {
                epochAfter = ep;
                break;
            }
            await Task.Delay(50);
        }
        That(epochAfter.Length > 0 && epochAfter != epochBefore, "边车重启后生成新 epoch");

        // 触发控制面调用 -> 客户端自动检测到 epoch 变化并全量 /v1/sync 恢复影子状态
        var viewA2 = relay.Rewrite(group, 100, input, null);
        var viewB2 = relay.Rewrite(group, 200, input, null);
        ushort portAB = EndpointOf(viewA2.Single(r => r.Actor == 200)).Port;
        ushort portBA = EndpointOf(viewB2.Single(r => r.Actor == 100)).Port;

        Send(a, portAB, "after-crash-a");
        await Task.Delay(40);
        Send(b, portBA, "after-crash-b");
        var bGot = await ReceiveAsync(b, 1000);
        var aGot = await ReceiveAsync(a, 1000);
        That(bGot.Received && Encoding.UTF8.GetString(bGot.Data) == "after-crash-a", "边车崩溃重启并同步后 A->B 立即恢复转发");
        That(aGot.Received && Encoding.UTF8.GetString(aGot.Data) == "after-crash-b", "边车崩溃重启并同步后 B->A 立即恢复转发");
        That(fixture.Events("party_relay_sidecar_synced").Any(e => e.GetProperty("Succeeded").GetBoolean()),
            "边车重启同步日志 party_relay_sidecar_synced 记录成功");
        _ = viewA1;
        _ = viewB1;
    }

    internal static string? LocateSidecarBinary()
    {
        if (Environment.GetEnvironmentVariable("DFO_PARTY_RELAY_SIDECAR_BIN") is { Length: > 0 } envPath && File.Exists(envPath))
            return envPath;
        string exeName = OperatingSystem.IsWindows() ? "dnf95-party-relay.exe" : "dnf95-party-relay";
        string beside = Path.Combine(AppContext.BaseDirectory, exeName);
        if (File.Exists(beside)) return beside;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; depth < 8 && dir is not null; depth++, dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "Tools", "PartyRelaySidecar", "target", "release", exeName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    static Socket Client()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return socket;
    }

    static ushort LocalPort(Socket socket) => checked((ushort)((IPEndPoint)socket.LocalEndPoint!).Port);

    static void Send(Socket socket, ushort port, string text) =>
        socket.SendTo(Encoding.UTF8.GetBytes(text), SocketFlags.None, new IPEndPoint(IPAddress.Loopback, port));

    static async Task<(bool Received, byte[] Data, IPEndPoint? Source)> ReceiveAsync(Socket socket, int milliseconds)
    {
        byte[] buffer = new byte[2048];
        using var timeout = new CancellationTokenSource(milliseconds);
        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
        try
        {
            var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, remote, timeout.Token);
            return (true, buffer[..result.ReceivedBytes], result.RemoteEndPoint as IPEndPoint);
        }
        catch (OperationCanceledException) { return (false, [], null); }
        catch (SocketException) { return (false, [], null); }
        catch (ObjectDisposedException) { return (false, [], null); }
    }

    static PartyEndpointRow Row(ushort actor, ushort port = 50000) =>
        new(actor, new PartyEndpoint(1, Raw("10.0.0.5"), Raw("192.168.8.1"), port, 1400), actor + 1000u, 100);

    static PartyEndpoint EndpointOf(PartyEndpointRow row) =>
        row.Endpoint ?? throw new InvalidOperationException("端点行缺少端点");

    static uint Raw(string address) => BinaryPrimitives.ReadUInt32LittleEndian(IPAddress.Parse(address).GetAddressBytes());

    static int FreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    static int FreeUdpBase(int count)
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int start = Random.Shared.Next(22000, 46000 - count);
            var sockets = new List<Socket>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    sockets.Add(s);
                    s.Bind(new IPEndPoint(IPAddress.Loopback, start + i));
                }
                return start;
            }
            catch (SocketException) { }
            finally { foreach (var s in sockets) s.Dispose(); }
        }
        throw new InvalidOperationException("找不到连续空闲UDP端口");
    }

    sealed class SidecarFixture : IDisposable
    {
        readonly string binary;
        readonly string directory;
        readonly int controlPort;
        readonly int basePort;
        readonly int poolSize;
        readonly int rebindSeconds;
        Process? process;

        public ServerLog Log { get; }
        public SidecarPartyRelayClient Client { get; }

        public SidecarFixture(string binary, int poolSize, int rebindSeconds = 60)
        {
            this.binary = binary;
            this.poolSize = poolSize;
            this.rebindSeconds = rebindSeconds;
            directory = Path.Combine(Path.GetTempPath(), "S5A9-sidecar-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Log = new ServerLog(directory, null, true);
            controlPort = FreeTcpPort();
            basePort = FreeUdpBase(poolSize);
            StartProcess();
            var options = new ServerOptions
            {
                PartyRelayEnabled = true,
                PartyRelayMode = PartyRelayMode.Sidecar,
                PartyRelayEndpoint = $"http://127.0.0.1:{controlPort}",
                PartyRelayBasePort = basePort,
                PartyRelayPoolSize = poolSize,
                PartyRelayRebindTimeoutSeconds = rebindSeconds,
                PublicAddress = "203.0.113.7"
            };
            Client = SidecarPartyRelayClient.Start(options, Log)
                ?? throw new InvalidOperationException("SidecarPartyRelayClient 启动握手失败");
        }

        void StartProcess()
        {
            var psi = new ProcessStartInfo(binary)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in new[]
            {
                "--bind-ip", "127.0.0.1",
                "--public-address", "203.0.113.7",
                "--base-port", basePort.ToString(),
                "--pool-size", poolSize.ToString(),
                "--rebind-timeout", rebindSeconds.ToString(),
                "--control", $"http://127.0.0.1:{controlPort}",
                "--test-clock"
            })
            {
                psi.ArgumentList.Add(arg);
            }
            process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 Rust 边车进程");
        }

        public void RestartSidecarProcess()
        {
            KillProcess();
            Thread.Sleep(80);
            StartProcess();
        }

        void KillProcess()
        {
            if (process is null) return;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(2000);
                }
            }
            catch { }
            finally
            {
                process.Dispose();
                process = null;
            }
        }

        public async Task<JsonElement> GetMetricsAsync()
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            string json = await http.GetStringAsync($"http://127.0.0.1:{controlPort}/v1/metrics");
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }

        public List<JsonElement> Events(string kind)
        {
            Log.Flush();
            string path = Path.Combine(directory, "server.jsonl");
            var details = new List<JsonElement>();
            if (!File.Exists(path)) return details;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                using var document = JsonDocument.Parse(line);
                if (document.RootElement.GetProperty("Kind").GetString() == kind)
                    details.Add(document.RootElement.GetProperty("Detail").Clone());
            }
            return details;
        }

        public void Dispose()
        {
            Client.Dispose();
            KillProcess();
            Log.Dispose();
            if (Directory.Exists(directory)) TestFiles.DeleteDirectory(directory, true);
        }
    }
}
