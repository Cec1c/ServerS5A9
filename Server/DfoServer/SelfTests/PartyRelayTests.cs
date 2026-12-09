using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DfoServer.Game.Party;
using DfoServer.Infrastructure;
using DfoServer.Network.Builders;
using DfoServer.Network.Relay;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static class PartyRelayTests
{
    public static async Task RunAsync()
    {
        int checks = Count;
        RunAddressAndPorts();
        await RunForwardingAsync();
        await RunRemappedSourcePortsAsync();
        await RunStableBindingsAsync();
        await RunUnlearnedPriorityAsync();
        await RunHasUnlearnedRejectAsync();
        await RunObservedAddressPriorityAsync();
        await RunReportedPortPriorityAsync();
        await RunDifferentAddressesAsync();
        await RunObservedAddressRefreshAsync();
        await RunTimeoutRebindAsync();
        await RunMultipleTimeoutAsync();
        await RunRebindDisabledAsync();
        await RunMembershipChangeAsync();
        await RunDirectedLegsAsync();
        await RunDirectedRotationAndCgnatAsync();
        RunExhaustionLog();
        Console.WriteLine($"PASS {Count - checks} 组队UDP中转有向点对点腿、CGNAT多IP放行、轮转冷却、共用端口回退与成员保留断言");
    }

    static void RunAddressAndPorts()
    {
        That(!PartyRelayService.ShouldRelay(1) && PartyRelayService.ShouldRelay(2), "单人队伍不启用中转");
        using var log = new ServerLog(Path.GetTempPath(), null, false);
        int basePort = FreeBase(4);
        var options = new ServerOptions
        {
            PartyRelayBasePort = basePort, PartyRelayPoolSize = 4, PublicAddress = "203.0.113.7"
        };
        using var relay = PartyRelayService.Start(options, log, IPAddress.Loopback) ??
            throw new InvalidOperationException("中转启用时未能绑定回环端口池");
        That(relay.BoundPorts == 4, "中转完整绑定配置的端口池");

        var originalA = Row(101, 50001);
        var originalB = Row(102, 50002);
        var rewritten = relay.Rewrite(PartyRelayGroup.Party(7), [originalA, originalB], IPAddress.Parse("198.51.100.9"));
        var afterA = EndpointOf(rewritten[0]);
        var afterB = EndpointOf(rewritten[1]);
        That(rewritten.Length == 2 && rewritten[0].Actor == 101 && rewritten[1].Actor == 102 &&
            rewritten[0].Account == originalA.Account, "地址替换保留全体成员与账号");
        That(afterA.OuterAddress == Raw("203.0.113.7") && afterB.OuterAddress == Raw("203.0.113.7"),
            "每名成员的OuterAddress都填服务器地址");
        That(afterA.Port == afterB.Port && afterA.Port >= basePort && afterA.Port < basePort + 4,
            "同队所有成员共用同一个中转端口");
        That(afterA.InnerAddress == Raw("203.0.113.7") &&
            afterB.InnerAddress == Raw("203.0.113.7"), "中继行InnerAddress同样覆写为服务器地址，防止同局域网双开打向内网黑洞");
        That(afterA.Nat == 1 && afterA.Mtu == 512 &&
            afterB.Nat == 1 && afterB.Mtu == 512,
            "中继行统一覆写Nat=1与Mtu=512，匹配90/95客户端直连中继要求");

        var wire = PartyPackets.Endpoints(rewritten);
        That(wire.Length == 45 && wire[0] == 2, "NOTI11仍为既有count加22B行宽");
        That(wire.AsSpan(7, 4).SequenceEqual(IPAddress.Parse("203.0.113.7").GetAddressBytes()) &&
            wire.AsSpan(29, 4).SequenceEqual(IPAddress.Parse("203.0.113.7").GetAddressBytes()),
            "NOTI11两行OuterAddress字节均为服务器地址");
        ushort shared = afterA.Port;
        That(wire[11] == (byte)(shared >> 8) && wire[12] == (byte)shared &&
            wire[33] == (byte)(shared >> 8) && wire[34] == (byte)shared,
            "NOTI11两名成员的Port均为同一队端口且保持网络字节序");

        int first = afterA.Port;
        int again = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(7), [Row(101)], null)[0]).Port;
        That(again == first, "同一队伍稳定使用同一共用端口");
        int otherGroup = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(8), [Row(103)], null)[0]).Port;
        That(otherGroup != first, "不同队伍分配不同中转端口");
        int arenaGroup = EndpointOf(relay.Rewrite(PartyRelayGroup.Arena(7), [Row(104)], null)[0]).Port;
        That(arenaGroup != first && arenaGroup != otherGroup, "同编号的队伍与决斗房间按scope隔离端口");

        relay.Release(PartyRelayGroup.Party(7), 102);
        int afterMemberRelease = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(7), [Row(101)], null)[0]).Port;
        That(afterMemberRelease == first, "成员离开后共用端口仍保留给剩余成员");
        relay.Release(PartyRelayGroup.Party(7), [101]);
        int reused = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(9), [Row(201)], null)[0]).Port;
        That(reused == first, "最后一名成员离开后端口可被新队伍复用");

        // 关闭开关时调用侧不创建服务，NOTI11保持客户端上报的私网地址与端口。
        That(PartyRelayService.Start(new ServerOptions { PartyRelayEnabled = false }, log, IPAddress.Loopback) is null,
            "PartyRelay Off时不创建中转服务");
        byte[] unchanged = PartyPackets.Endpoints([Row(101)]);
        That(unchanged.AsSpan(7, 4).SequenceEqual(IPAddress.Parse("192.168.8.1").GetAddressBytes()),
            "关闭中转时OuterAddress仍为客户端上报值");
        That(unchanged[11] == 0xC3 && unchanged[12] == 0x50, "关闭中转时Port仍为客户端上报值");

        // 未配置公网地址且server-ip=connection时，用该连接实际抵达的本地地址。
        using var fallback = PartyRelayService.Start(new ServerOptions
        {
            PartyRelayBasePort = FreeBase(2), PartyRelayPoolSize = 2, AdvertisedAddress = "connection"
        }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("回退地址测试无法绑定端口池");
        var fallbackRow = fallback.Rewrite(PartyRelayGroup.Party(1), [Row(301)], IPAddress.Parse("198.51.100.9"));
        That(EndpointOf(fallbackRow[0]).OuterAddress == Raw("198.51.100.9"), "无公网配置时使用连接本地地址");

        RunLru(log);
    }

    static void RunLru(ServerLog log)
    {
        using var relay = PartyRelayService.Start(new ServerOptions
        {
            PartyRelayBasePort = FreeBase(2), PartyRelayPoolSize = 2, PublicAddress = "203.0.113.7"
        }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("LRU测试无法绑定端口池");
        int first = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(1), [Row(1)], null)[0]).Port;
        int second = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(2), [Row(2)], null)[0]).Port;
        That(first != second, "两队占满两个端口");
        _ = relay.Rewrite(PartyRelayGroup.Party(1), [Row(1)], null);
        int third = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(3), [Row(3)], null)[0]).Port;
        That(third == second, "端口耗尽时回收最久未使用的整队端口");
        int moved = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(2), [Row(2)], null)[0]).Port;
        That(moved == first && moved != second, "被回收队伍重新构包时获得新的可用端口");
    }

    static async Task RunForwardingAsync()
    {
        using var log = new ServerLog(Path.GetTempPath(), null, false);
        int basePort = FreeBase(4);
        using var relay = PartyRelayService.Start(new ServerOptions
        {
            PartyRelayBasePort = basePort, PartyRelayPoolSize = 4, PublicAddress = "203.0.113.7"
        }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("转发测试无法绑定端口池");
        relay.Observe(1, IPAddress.Loopback);
        relay.Observe(2, IPAddress.Loopback);
        relay.Observe(3, IPAddress.Loopback);
        using var a = Client();
        using var b = Client();
        using var c = Client();
        // 两台机器同公网IP但NAT源端口不同：上报端口就是各自实际UDP源端口，按来源端口即可区分。
        var groupOne = relay.Rewrite(PartyRelayGroup.Party(1), [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        ushort portA = EndpointOf(groupOne[0]).Port;
        ushort portB = EndpointOf(groupOne[1]).Port;
        That(portA == portB, "同队两名成员拿到同一队端口");
        ushort portC = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(2), [Row(3, LocalPort(c))], null)[0]).Port;
        That(portC != portA, "跨队端口隔离");

        // 先让B学到自己的公网来源；此时同队A尚未学习，转发没有目标。
        Send(b, portB, "b-hello");
        await Task.Delay(50);
        Send(a, portA, "a-hello");
        var hello = await ReceiveAsync(b, 1000);
        That(hello.Received && Encoding.UTF8.GetString(hello.Data) == "a-hello", "同公网IP不同源端口的队友收到转发");
        That(hello.Source is { } helloSource && helloSource.Port == portA && helloSource.Address.Equals(IPAddress.Loopback),
            "转发源端口为队端口且源IP为服务器地址");
        That(!(await ReceiveAsync(a, 250)).Received, "中转不回送发送者本人");

        Send(b, portA, "b-data");
        var data = await ReceiveAsync(a, 1000);
        That(data.Received && Encoding.UTF8.GetString(data.Data) == "b-data" &&
            data.Source is { } dataSource && dataSource.Port == portA, "反向互转成功且源端口仍为队端口");

        Send(c, portC, "c-hello");
        await Task.Delay(50);
        Send(c, portC, "c-data");
        That(!(await ReceiveAsync(a, 250)).Received && !(await ReceiveAsync(b, 250)).Received,
            "不同队伍的成员数据不跨队转发");

        Send(a, portA, "a-only");
        var only = await ReceiveAsync(b, 1000);
        That(only.Received && Encoding.UTF8.GetString(only.Data) == "a-only", "双向学习后同队转发持续有效");
        That(!(await ReceiveAsync(c, 250)).Received, "本队数据不会转发给其他队伍");

        // 来源IP相同但来源端口既非成员上报端口又非已学习来源时，视为陌生来源丢弃。
        using var stranger = Client();
        Send(stranger, portA, "stranger");
        That(!(await ReceiveAsync(a, 250)).Received && !(await ReceiveAsync(b, 250)).Received,
            "队内来源已全部学习后陌生来源被丢弃");
    }

    // 模拟家用路由器改写了源端口：客户端上报端口与实际NAT源端口不同。
    // 服务端先按来源IP+来源端口学习，两个不同源端口分别固定到两名成员后仍可双向互转。
    static async Task RunRemappedSourcePortsAsync()
    {
        using var log = new ServerLog(Path.GetTempPath(), null, false);
        int basePort = FreeBase(2);
        using var relay = PartyRelayService.Start(new ServerOptions
        {
            PartyRelayBasePort = basePort, PartyRelayPoolSize = 2, PublicAddress = "203.0.113.7"
        }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("源端口改写测试无法绑定端口池");
        relay.Observe(11, IPAddress.Loopback);
        relay.Observe(12, IPAddress.Loopback);
        using var x = Client();
        using var y = Client();
        var rows = relay.Rewrite(PartyRelayGroup.Party(5), [Row(11, 50000), Row(12, 50001)], null);
        ushort shared = EndpointOf(rows[0]).Port;
        That(shared == EndpointOf(rows[1]).Port, "NAT改写源端口时两人仍共用队端口");

        Send(y, shared, "y-hello");
        await Task.Delay(50);
        Send(x, shared, "x-hello");
        var hello = await ReceiveAsync(y, 1000);
        That(hello.Received && Encoding.UTF8.GetString(hello.Data) == "x-hello", "上报端口不等于NAT源端口时仍能按来源端口学习并互转");
        That(hello.Source is { } helloSource && helloSource.Port == shared, "学习后的转发源端口为队端口");

        Send(x, shared, "x-data");
        var sent = await ReceiveAsync(y, 1000);
        That(sent.Received && Encoding.UTF8.GetString(sent.Data) == "x-data" &&
            sent.Source is { } sentSource && sentSource.Port == shared, "两个NAT源端口稳定对应两名成员");
        Send(y, shared, "y-data");
        var back = await ReceiveAsync(x, 1000);
        That(back.Received && Encoding.UTF8.GetString(back.Data) == "y-data" &&
            back.Source is { } backSource && backSource.Port == shared, "反向互转同样从队端口发出");
    }

    // 场景1/2：同IP两成员的两个端口必须各自固定；第三个端口在全学习且无人超时时被拒绝。
    static async Task RunStableBindingsAsync()
    {
        using (var relay = new RelayFixture())
        using (var a = Client())
        using (var b = Client())
        {
            var group = PartyRelayGroup.Party(21);
            ushort shared = relay.Assign(group, (1, LocalPort(a)), (2, LocalPort(b)));
            for (int index = 0; index < 100; index++)
            {
                Send(index % 2 == 0 ? a : b, shared, "alternate-" + index);
                await Task.Delay(2);
            }
            await Task.Delay(250);
            var peers = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
            That(peers.Count == 2, "同IP两成员各学习一次来源，没有反复重绑");
            That(peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 1 &&
                    detail.GetProperty("PeerPort").GetInt32() == LocalPort(a)) &&
                peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 2 &&
                    detail.GetProperty("PeerPort").GetInt32() == LocalPort(b)),
                "两个NAT源端口分别固定到两个成员");
            var states = peers.Select(detail => detail.GetProperty("State").GetString())
                .OrderBy(state => state).ToArray();
            That(states.Length == 2 && states[0] == "assigned-unlearned" && states[1] == "learned",
                "首次学习区分assigned-unlearned与learned");
            That(relay.Events("party_relay_rebind").Count == 0, "100个交替包期间重绑次数为0");
            relay.Service.FlushStats();
            var stats = relay.Events("party_relay_forward").Where(detail => IsGroup(detail, group)).ToList();
            That(stats.Count == 1 && stats[0].GetProperty("SourceRebinds").GetInt64() == 0 &&
                stats[0].GetProperty("PeersLearned").GetInt32() == 2 &&
                stats[0].GetProperty("Unlearned").GetInt32() == 0,
                "统计确认两名成员已学习且SourceRebinds为0");
        }

        using (var relay = new RelayFixture())
        using (var a = Client())
        using (var b = Client())
        using (var intruder = Client())
        {
            var group = PartyRelayGroup.Party(22);
            ushort shared = relay.Assign(group, (1, LocalPort(a)), (2, LocalPort(b)));
            Send(a, shared, "learn-a");
            await Task.Delay(100);
            Send(b, shared, "learn-b");
            await Task.Delay(150);
            Send(intruder, shared, "third-port");
            await Task.Delay(250);
            var rejects = relay.Events("party_relay_bind_reject")
                .Where(detail => IsGroup(detail, group)).ToList();
            That(rejects.Count == 1 && rejects[0].GetProperty("Reason").GetString() == "no-timeout",
                "同IP第三端口在全学习且无人超时时被拒绝");
            That(relay.Events("party_relay_rebind").Count == 0, "第三端口没有抢走前两名成员的映射");
            That(relay.Events("party_relay_peer").Count(detail => IsGroup(detail, group)) == 2,
                "第三端口被拒后仍只有两条学习记录");
            await DrainAsync(a);
            await DrainAsync(b);
            Send(a, shared, "a-after");
            var toB = await ReceiveAsync(b, 1000);
            That(toB.Received && Encoding.UTF8.GetString(toB.Data) == "a-after", "第三端口被拒后A仍可转发给B");
            Send(b, shared, "b-after");
            var toA = await ReceiveAsync(a, 1000);
            That(toA.Received && Encoding.UTF8.GetString(toA.Data) == "b-after", "第三端口被拒后B仍可转发给A");
        }
    }

    // 场景6：只要还有未学习成员，陌生端口只能分配给未学习者，不能抢已学习的成员。
    static async Task RunUnlearnedPriorityAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(25);
        // B完全没被TCP Observe（PeerAddress为空），复现线上“Actor7已学习、另一成员从未认出”的现场；
        // 此时新端口仍必须归未学习的B，不能因为同IP下只有Actor1可匹配就抢Actor1。
        relay.Service.Observe(1, IPAddress.Loopback);
        ushort shared = relay.AssignWithoutObserve(group, (1, LocalPort(a)), (2, 9999));
        Send(a, shared, "a-first");
        await Task.Delay(150);
        var firstPeers = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
        That(firstPeers.Count == 1 && firstPeers[0].GetProperty("Actor").GetInt32() == 1,
            "先到达的来源固定给Actor1");

        using var b2 = Client();
        Send(b2, shared, "b-unknown");
        var toA = await ReceiveAsync(a, 1000);
        That(toA.Received && Encoding.UTF8.GetString(toA.Data) == "b-unknown",
            "陌生端口分配给尚未学习的成员并立即参与转发");
        var peers = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
        That(peers.Count == 2, "陌生端口学习后两人各有一条绑定记录");
        That(peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 1 &&
                detail.GetProperty("PeerPort").GetInt32() == LocalPort(a)) &&
            peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 2 &&
                detail.GetProperty("PeerPort").GetInt32() == LocalPort(b2)),
            "已学习的Actor1没有被新来源抢走，新来源归Actor2");
        That(peers.All(detail => detail.GetProperty("State").GetString() != "rebound"),
            "未学习成员存在时不会发生重绑");
        That(relay.Events("party_relay_bind_reject").Count == 0, "陌生端口分配给未学习者时不产生bind_reject");
        Send(a, shared, "a-back");
        var toB = await ReceiveAsync(b2, 1000);
        That(toB.Received && Encoding.UTF8.GetString(toB.Data) == "a-back", "补齐后的配对可反向转发");
    }

    // 场景6补充：陌生来源IP不属于任何已观测成员时，不能把已学习成员改绑，记录has-unlearned。
    static async Task RunHasUnlearnedRejectAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        var group = PartyRelayGroup.Party(28);
        // Actor1的TCP来源是别的公网IP；Actor2没有Observe。Loopback来源归不到任何未学习者。
        relay.Service.Observe(1, IPAddress.Parse("203.0.113.7"));
        ushort shared = relay.AssignWithoutObserve(group, (1, LocalPort(a)), (2, 9999));
        Send(a, shared, "not-a-member-source");
        await Task.Delay(200);
        var rejects = relay.Events("party_relay_bind_reject").Where(detail => IsGroup(detail, group)).ToList();
        That(rejects.Count == 1 && rejects[0].GetProperty("Reason").GetString() == "has-unlearned",
            "来源IP不属于任何已观测成员且队内仍有未学习者时记录has-unlearned");
        That(relay.Events("party_relay_rebind").Count == 0, "has-unlearned拒绝不会触发重绑");
    }

    // 已观测成员的来源不能被编号更小、没有自身地址的队员抢走；也覆盖两人上报同一端口。
    static async Task RunObservedAddressPriorityAsync()
    {
        foreach (bool matchingPort in new[] { false, true })
        {
            using var relay = new RelayFixture();
            using var known = Client();
            using var unknown = Client();
            var group = PartyRelayGroup.Party((ushort)(matchingPort ? 30 : 29));
            ushort reported = matchingPort ? LocalPort(known) : (ushort)(LocalPort(known) == 29648 ? 29649 : 29648);
            relay.Service.Observe(55, IPAddress.Loopback);
            ushort shared = relay.AssignWithoutObserve(group, (2, reported), (55, reported));
            Send(known, shared, "known-55-first");
            await Task.Delay(150);
            var first = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
            That(first.Count == 1 && first[0].GetProperty("Actor").GetInt32() == 55,
                "自身来源匹配的Actor55优先于未观测的Actor2，不能按小编号抢占队友地址");
            Send(unknown, shared, "same-nat-2");
            var toKnown = await ReceiveAsync(known, 1000);
            That(toKnown.Received && Encoding.UTF8.GetString(toKnown.Data) == "same-nat-2",
                "明确来源先绑定后，同NAT未观测队员仍可学习并转发");
            Send(known, shared, "known-back");
            var toUnknown = await ReceiveAsync(unknown, 1000);
            That(toUnknown.Received && Encoding.UTF8.GetString(toUnknown.Data) == "known-back",
                "来源优先不破坏同NAT反向互转");
        }
    }

    // 自身IP优先只能作为端口匹配后的判据，保留同NAT未知成员的明确上报端口信号。
    static async Task RunReportedPortPriorityAsync()
    {
        using var relay = new RelayFixture();
        using var known = Client();
        using var unknown = Client();
        var group = PartyRelayGroup.Party(31);
        relay.Service.Observe(55, IPAddress.Loopback);
        ushort shared = relay.AssignWithoutObserve(group, (2, LocalPort(unknown)), (55, LocalPort(known)));
        Send(unknown, shared, "unknown-port-match");
        await Task.Delay(150);
        var first = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
        That(first.Count == 1 && first[0].GetProperty("Actor").GetInt32() == 2,
            "同NAT未观测Actor2的明确端口匹配优先于其他成员的IP匹配");
        Send(known, shared, "known-second");
        var received = await ReceiveAsync(unknown, 1000);
        That(received.Received && Encoding.UTF8.GetString(received.Data) == "known-second",
            "先收到未知成员的明确端口时，两人仍可建立互转");
    }

    // 用两个不同回环地址模拟不同公网，端口均被NAT改写且Actor55先发包。
    static async Task RunDifferentAddressesAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        using var b = Client(IPAddress.Parse("127.0.0.2"));
        var group = PartyRelayGroup.Party(32);
        relay.Service.Observe(55, IPAddress.Loopback);
        relay.Service.Observe(2, IPAddress.Parse("127.0.0.2"));
        ushort shared = relay.AssignWithoutObserve(group, (2, 29648), (55, 29648));
        Send(a, shared, "address-55");
        await Task.Delay(100);
        Send(b, shared, "address-2");
        var toA = await ReceiveAsync(a, 1000);
        That(toA.Received && Encoding.UTF8.GetString(toA.Data) == "address-2", "不同公网来源的Actor2可正常转发给Actor55");
        Send(a, shared, "address-back");
        var toB = await ReceiveAsync(b, 1000);
        That(toB.Received && Encoding.UTF8.GetString(toB.Data) == "address-back", "不同公网来源可双向转发");
        var peers = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
        That(peers.Count == 2 && peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 55 &&
                detail.GetProperty("Address").GetString() == "127.0.0.1") &&
            peers.Any(detail => detail.GetProperty("Actor").GetInt32() == 2 &&
                detail.GetProperty("Address").GetString() == "127.0.0.2"),
            "不同公网来源严格绑定到各自角色，不能按小Actor错绑");
        That(relay.Events("party_relay_bind_reject").Count == 0, "已登记双方来源的跨公网组队没有has-unlearned拒绝");
    }

    static async Task RunObservedAddressRefreshAsync()
    {
        using var relay = new RelayFixture();
        using var old = Client();
        using var teammate = Client();
        using var current = Client(IPAddress.Parse("127.0.0.2"));
        var group = PartyRelayGroup.Party(33);
        ushort shared = relay.Assign(group, (2, LocalPort(old)), (55, LocalPort(teammate)));
        Send(old, shared, "old-address");
        await Task.Delay(100);
        Send(teammate, shared, "teammate");
        That((await ReceiveAsync(old, 1000)).Received, "换网前先建立原地址绑定");
        relay.Service.Observe(2, IPAddress.Parse("127.0.0.2"));
        Send(old, shared, "stale-address");
        That(!(await ReceiveAsync(teammate, 200)).Received, "刷新公网来源后拒绝角色的旧地址");
        Send(current, shared, "new-address");
        var toTeammate = await ReceiveAsync(teammate, 1000);
        That(toTeammate.Received && Encoding.UTF8.GetString(toTeammate.Data) == "new-address",
            "刷新来源后新公网立即可学习，不等待旧映射超时");
        Send(teammate, shared, "new-address-back");
        var back = await ReceiveAsync(current, 1000);
        That(back.Received && Encoding.UTF8.GetString(back.Data) == "new-address-back",
            "刷新单个角色来源后保留队友映射并恢复反向转发");
    }

    // 场景3：A静默60s后从新端口发来，恰好一人超时，允许重绑一次；旧端口之后不能再抢回。
    static async Task RunTimeoutRebindAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(23);
        ushort shared = relay.Assign(group, (1, LocalPort(a)), (2, LocalPort(b)));
        Send(a, shared, "a-learn");
        await Task.Delay(100);
        Send(b, shared, "b-learn");
        var bLearned = await ReceiveAsync(a, 1000);
        That(bLearned.Received && Encoding.UTF8.GetString(bLearned.Data) == "b-learn", "重绑前两名成员均已学习");

        relay.Time.Advance(TimeSpan.FromSeconds(61));
        Send(b, shared, "b-active");
        var active = await ReceiveAsync(a, 1000);
        That(active.Received && Encoding.UTF8.GetString(active.Data) == "b-active", "A静默期间活跃的B仍可转发");

        using var a2 = Client();
        Send(a2, shared, "a-rebound");
        var rebound = await ReceiveAsync(b, 1000);
        That(rebound.Received && Encoding.UTF8.GetString(rebound.Data) == "a-rebound",
            "恰好一名成员超时后新NAT来源可重绑并恢复转发");
        var rebinds = relay.Events("party_relay_rebind").Where(detail => IsGroup(detail, group)).ToList();
        That(rebinds.Count == 1 &&
            rebinds[0].GetProperty("Actor").GetInt32() == 1 &&
            rebinds[0].GetProperty("OldPort").GetInt32() == LocalPort(a) &&
            rebinds[0].GetProperty("NewPort").GetInt32() == LocalPort(a2) &&
            rebinds[0].GetProperty("IntervalSeconds").GetDouble() >= 60 &&
            rebinds[0].GetProperty("Reason").GetString() == "timeout",
            "party_relay_rebind记录旧/新来源、静默间隔与timeout原因");
        var peerEvents = relay.Events("party_relay_peer").Where(detail => IsGroup(detail, group)).ToList();
        That(peerEvents.Count == 3 && peerEvents[^1].GetProperty("State").GetString() == "rebound",
            "重绑的party_relay_peer标记State=rebound");

        for (int index = 0; index < 10; index++)
        {
            Send(a2, shared, "a-stable-" + index);
            var aToB = await ReceiveAsync(b, 1000);
            That(aToB.Received && Encoding.UTF8.GetString(aToB.Data) == "a-stable-" + index,
                "重绑后新来源持续向B转发");
            Send(b, shared, "b-stable-" + index);
            var bToA = await ReceiveAsync(a2, 1000);
            That(bToA.Received && Encoding.UTF8.GetString(bToA.Data) == "b-stable-" + index,
                "重绑后B持续向新来源转发");
        }

        // 旧端口再发包：A已经在新来源上活跃，旧来源只是陌生来源，不能把映射抢回去。
        Send(a, shared, "stale");
        await Task.Delay(200);
        That(!(await ReceiveAsync(b, 200)).Received, "旧端口回头包被拒绝，不会把A抢回旧来源");
        Send(a2, shared, "still-bound");
        var still = await ReceiveAsync(b, 1000);
        That(still.Received && Encoding.UTF8.GetString(still.Data) == "still-bound", "拒绝旧端口后A仍固定在新来源");
        relay.Service.FlushStats();
        var stats = relay.Events("party_relay_forward").Where(detail => IsGroup(detail, group)).ToList();
        That(stats.Count == 1 && stats[0].GetProperty("SourceRebinds").GetInt64() == 1 &&
            stats[0].GetProperty("PeersLearned").GetInt32() == 2,
            "统计确认只发生一次重绑");
    }

    // 场景4：两名成员同时超时，新来源无法判定归属，必须拒绝而不是随便投给一人。
    static async Task RunMultipleTimeoutAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(24);
        ushort shared = relay.Assign(group, (1, LocalPort(a)), (2, LocalPort(b)));
        Send(a, shared, "a-learn");
        await Task.Delay(100);
        Send(b, shared, "b-learn");
        var learned = await ReceiveAsync(a, 1000);
        That(learned.Received && Encoding.UTF8.GetString(learned.Data) == "b-learn", "两人先完成来源学习");

        relay.Time.Advance(TimeSpan.FromSeconds(61));
        using var stranger = Client();
        Send(stranger, shared, "both-silent");
        await Task.Delay(250);
        That(!(await ReceiveAsync(a, 150)).Received && !(await ReceiveAsync(b, 150)).Received,
            "两人同时超时时陌生来源不投给任何队友");
        var rejects = relay.Events("party_relay_bind_reject").Where(detail => IsGroup(detail, group)).ToList();
        That(rejects.Count == 1 && rejects[0].GetProperty("Reason").GetString() == "multiple-timeout",
            "party_relay_bind_reject记录multiple-timeout");
        That(relay.Events("party_relay_rebind").Count == 0, "两名成员同时超时时不重绑");
        relay.Service.FlushStats();
        var stats = relay.Events("party_relay_forward").Where(detail => IsGroup(detail, group)).ToList();
        That(stats.Count == 1 && stats[0].GetProperty("SourceRebinds").GetInt64() == 0 &&
            stats[0].GetProperty("BindRejects").GetInt64() == 1,
            "统计确认multiple-timeout计入BindRejects且SourceRebinds为0");
    }

    // 场景7：--party-relay-rebind-timeout 0 时永不重绑。
    static async Task RunRebindDisabledAsync()
    {
        using var relay = new RelayFixture(rebindSeconds: 0);
        using var a = Client();
        using var b = Client();
        var group = PartyRelayGroup.Party(26);
        ushort shared = relay.Assign(group, (1, LocalPort(a)), (2, LocalPort(b)));
        Send(a, shared, "a-learn");
        await Task.Delay(100);
        Send(b, shared, "b-learn");
        var learned = await ReceiveAsync(a, 1000);
        That(learned.Received && Encoding.UTF8.GetString(learned.Data) == "b-learn", "禁用重绑测试先完成学习");

        relay.Time.Advance(TimeSpan.FromSeconds(61));
        Send(b, shared, "b-active");
        var active = await ReceiveAsync(a, 1000);
        That(active.Received && Encoding.UTF8.GetString(active.Data) == "b-active", "禁用重绑时活跃成员仍正常转发");
        using var a2 = Client();
        Send(a2, shared, "a-new");
        await Task.Delay(250);
        That(!(await ReceiveAsync(b, 200)).Received, "timeout=0时新来源不会被接受");
        var rejects = relay.Events("party_relay_bind_reject").Where(detail => IsGroup(detail, group)).ToList();
        That(rejects.Count == 1 && rejects[0].GetProperty("Reason").GetString() == "disabled",
            "timeout=0的拒绝记录Reason=disabled");
        That(relay.Events("party_relay_rebind").Count == 0, "timeout=0时永不写party_relay_rebind");
    }

    // 场景5：成员3→2时保留仍在队两人的来源映射，不整体清空、不要求重新学习。
    static async Task RunMembershipChangeAsync()
    {
        using var relay = new RelayFixture();
        using var a = Client();
        using var b = Client();
        using var c = Client();
        var group = PartyRelayGroup.Party(27);
        ushort shared = relay.Assign(group,
            (1, LocalPort(a)), (2, LocalPort(b)), (3, LocalPort(c)));
        Send(a, shared, "a-learn");
        await Task.Delay(80);
        Send(b, shared, "b-learn");
        var aFromB = await ReceiveAsync(a, 1000);
        That(aFromB.Received && Encoding.UTF8.GetString(aFromB.Data) == "b-learn", "三人队伍前两人完成学习");
        Send(c, shared, "c-learn");
        var aFromC = await ReceiveAsync(a, 1000);
        var bFromC = await ReceiveAsync(b, 1000);
        That(aFromC.Received && bFromC.Received, "第三名成员学习后向其余两人转发");

        relay.Service.FlushStats();
        var before = relay.Events("party_relay_forward").Where(detail => IsGroup(detail, group)).Single();
        That(before.GetProperty("Members").GetInt32() == 3 &&
            before.GetProperty("PeersLearned").GetInt32() == 3 &&
            before.GetProperty("Unlearned").GetInt32() == 0, "三人全部学习时PeersLearned为3");

        relay.Service.Release(group, 3);
        _ = relay.Service.Rewrite(group, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        That(relay.Events("party_relay_peer").Count(detail => IsGroup(detail, group)) == 3,
            "成员离开不触发剩余成员重新学习");
        Send(a, shared, "a-kept");
        var bGot = await ReceiveAsync(b, 1000);
        That(bGot.Received && Encoding.UTF8.GetString(bGot.Data) == "a-kept", "成员3离开后A的映射仍保留");
        Send(b, shared, "b-kept");
        var aGot = await ReceiveAsync(a, 1000);
        That(aGot.Received && Encoding.UTF8.GetString(aGot.Data) == "b-kept", "成员3离开后B的映射仍保留");

        relay.Service.FlushStats();
        var after = relay.Events("party_relay_forward").Where(detail => IsGroup(detail, group)).Last();
        That(after.GetProperty("Members").GetInt32() == 2 &&
            after.GetProperty("PeersLearned").GetInt32() == 2 &&
            after.GetProperty("Unlearned").GetInt32() == 0 &&
            after.GetProperty("SourceRebinds").GetInt64() == 0,
            "成员3→2后PeersLearned保持为2而不是归零");
    }

    // P2：LRU 抢占活跃队伍必须留下 party_relay_exhausted，60秒汇总带池水位与耗尽计数。
    static void RunExhaustionLog()
    {
        string directory = Path.Combine(Path.GetTempPath(), "S5A9-relay-pool-" + Guid.NewGuid().ToString("N"));
        ServerLog? log = null;
        PartyRelayService? relay = null;
        try
        {
            log = new ServerLog(directory, null, true);
            relay = PartyRelayService.Start(new ServerOptions
            {
                PartyRelayBasePort = FreeBase(2), PartyRelayPoolSize = 2, PublicAddress = "203.0.113.7"
            }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("端口耗尽测试无法绑定端口池");
            int first = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(1), [Row(1)], null)[0]).Port;
            int second = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(2), [Row(2)], null)[0]).Port;
            _ = relay.Rewrite(PartyRelayGroup.Party(1), [Row(1)], null);
            int third = EndpointOf(relay.Rewrite(PartyRelayGroup.Party(3), [Row(3)], null)[0]).Port;
            That(third == second && third != first, "端口耗尽时回收最久未使用的队伍端口");
            relay.FlushStats();
            log.Flush();
            string path = Path.Combine(directory, "server.jsonl");
            var exhausted = Logged(path, "party_relay_exhausted");
            That(exhausted.Count == 1 &&
                exhausted[0].GetProperty("Group").GetString() == "party:3" &&
                exhausted[0].GetProperty("ReclaimedGroup").GetString() == "party:2" &&
                exhausted[0].GetProperty("PoolSize").GetInt32() == 2 &&
                exhausted[0].GetProperty("ActiveGroups").GetInt32() == 2 &&
                exhausted[0].GetProperty("Port").GetInt32() == second,
                "party_relay_exhausted记录被抢占队、新队、池大小与活跃数");
            var stats = Logged(path, "party_relay_stats");
            That(stats.Count == 1 &&
                stats[0].GetProperty("PoolUsed").GetInt32() == 2 &&
                stats[0].GetProperty("PoolSize").GetInt32() == 2 &&
                stats[0].GetProperty("ExhaustedCount").GetInt64() == 1,
                "60秒汇总写入PoolUsed/PoolSize/ExhaustedCount");
        }
        finally
        {
            relay?.Dispose();
            log?.Dispose();
            if (Directory.Exists(directory)) TestFiles.DeleteDirectory(directory, true);
        }
    }

    static bool IsGroup(JsonElement detail, PartyRelayGroup group) =>
        detail.GetProperty("Group").GetString() == group.ToString();

    static Socket Client(IPAddress? address = null)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(address ?? IPAddress.Loopback, 0));
        return socket;
    }

    static ushort LocalPort(Socket socket) => checked((ushort)((IPEndPoint)socket.LocalEndPoint!).Port);

    static void Send(Socket socket, ushort port, string text) =>
        socket.SendTo(Encoding.UTF8.GetBytes(text), SocketFlags.None, new IPEndPoint(IPAddress.Loopback, port));

    static async Task DrainAsync(Socket socket)
    {
        while ((await ReceiveAsync(socket, 25)).Received) { }
    }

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

    static int FreeBase(int count)
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int start = Random.Shared.Next(20000, 45000 - count);
            var sockets = new List<Socket>();
            try
            {
                for (int index = 0; index < count; index++)
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    sockets.Add(socket);
                    socket.Bind(new IPEndPoint(IPAddress.Loopback, start + index));
                }
                return start;
            }
            catch (SocketException)
            {
            }
            finally
            {
                foreach (var socket in sockets) socket.Dispose();
            }
        }
        throw new InvalidOperationException("找不到连续空闲UDP端口");
    }

    static PartyEndpointRow Row(ushort actor, ushort port = 50000) =>
        new(actor, new PartyEndpoint(1, Raw("10.0.0.5"), Raw("192.168.8.1"), port, 1400), actor + 1000u, 100);

    static PartyEndpoint EndpointOf(PartyEndpointRow row) =>
        row.Endpoint ?? throw new InvalidOperationException("端点行缺少端点");

    static uint Raw(string address) => BinaryPrimitives.ReadUInt32LittleEndian(IPAddress.Parse(address).GetAddressBytes());

    // 只用于超时相关场景：时间戳单位与TimeSpan.Ticks一致，测试可直接推进61秒。
    sealed class ManualTimeProvider : TimeProvider
    {
        long timestamp = 1_000_000;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref timestamp, elapsed.Ticks);
    }

    // 每个场景使用独立的可控时钟与日志文件，避免定时器/统计跨场景串扰。
    sealed class RelayFixture : IDisposable
    {
        readonly string directory;
        public ServerLog Log { get; }
        public PartyRelayService Service { get; }
        public ManualTimeProvider Time { get; } = new();
        public string LogPath => Path.Combine(directory, "server.jsonl");

        public RelayFixture(int poolSize = 2, int rebindSeconds = 60)
        {
            directory = Path.Combine(Path.GetTempPath(), "S5A9-relay-" + Guid.NewGuid().ToString("N"));
            Log = new ServerLog(directory, null, true);
            Service = PartyRelayService.Start(new ServerOptions
            {
                PartyRelayBasePort = FreeBase(poolSize),
                PartyRelayPoolSize = poolSize,
                PublicAddress = "203.0.113.7",
                PartyRelayRebindTimeoutSeconds = rebindSeconds
            }, Log, IPAddress.Loopback, Time) ?? throw new InvalidOperationException("中转测试无法绑定端口池");
        }

        public ushort Assign(PartyRelayGroup group, params (ushort Actor, ushort Port)[] members)
        {
            foreach (var member in members) Service.Observe(member.Actor, IPAddress.Loopback);
            return AssignWithoutObserve(group, members);
        }

        public ushort AssignWithoutObserve(PartyRelayGroup group, params (ushort Actor, ushort Port)[] members)
        {
            var rows = members.Select(member => Row(member.Actor, member.Port)).ToArray();
            var rewritten = Service.Rewrite(group, rows, null);
            return EndpointOf(rewritten[0]).Port;
        }

        public List<JsonElement> Events(string kind)
        {
            Log.Flush();
            return Logged(LogPath, kind);
        }

        public void Dispose()
        {
            Service.Dispose();
            Log.Dispose();
            if (Directory.Exists(directory)) TestFiles.DeleteDirectory(directory, true);
        }
    }

    // 有向点对点中继腿专项：3人队分配6个独立端口，每个收件人看到不同队友有不同端口、Inner=Outer=serverIP/Nat=1/Mtu=512、
    // 精准单播不向第三方广播、冷启动首包自动缓存补发、NAT换源端口零丢包平滑切换、成员离队后剩余队友不断流。
    static async Task RunDirectedLegsAsync()
    {
        using var log = new ServerLog(Path.GetTempPath(), null, false);
        int basePort = FreeBase(12);
        using var relay = PartyRelayService.Start(new ServerOptions
        {
            PartyRelayBasePort = basePort, PartyRelayPoolSize = 12, PublicAddress = "203.0.113.7"
        }, log, IPAddress.Loopback) ?? throw new InvalidOperationException("有向腿测试无法绑定端口池");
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
            "3人队有向中继必须分配6个互不相同的端口");
        That(viewA.All(row => EndpointOf(row) is { Nat: 1, Mtu: 512 } ep &&
            ep.InnerAddress == Raw("203.0.113.7") && ep.OuterAddress == Raw("203.0.113.7")),
            "有向中继行统一覆写Inner=Outer=serverIP, Nat=1, Mtu=512");

        // 冷启动首包缓冲：A 先给 B 发首包（此时 B 尚未发包），随后 B 发首包给 A，双方均立即收到对方的首包！
        Send(a, portAB, "a-first-buffered");
        await Task.Delay(50);
        Send(b, portBA, "b-first");
        var bGot = await ReceiveAsync(b, 1000);
        var aGot = await ReceiveAsync(a, 1000);
        That(bGot.Received && Encoding.UTF8.GetString(bGot.Data) == "a-first-buffered" && bGot.Source?.Port == portBA,
            "冷启动首包在B发包后立即从B眼中的A端口(portBA)补发给B");
        That(aGot.Received && Encoding.UTF8.GetString(aGot.Data) == "b-first" && aGot.Source?.Port == portAB,
            "B的首包立即从A眼中的B端口(portAB)转发给A");

        // C 也学习到与 A/B 的腿后，A 只发给 B 的包绝不能广播给 C！
        Send(c, portCA, "c-to-a");
        Send(a, portAC, "a-to-c");
        _ = await ReceiveAsync(c, 500);
        _ = await ReceiveAsync(a, 500);
        Send(a, portAB, "unicast-a-to-b");
        var bUnicast = await ReceiveAsync(b, 1000);
        That(bUnicast.Received && Encoding.UTF8.GetString(bUnicast.Data) == "unicast-a-to-b" && bUnicast.Source?.Port == portBA,
            "A发给B的数据精确单播送达B");
        That(!(await ReceiveAsync(c, 150)).Received, "A发给B的数据绝不广播给无关队友C");

        // NAT 临时换源端口：A 换用新 socket 发给 B，应立即平滑切换且零丢包！
        using var aMoved = Client();
        Send(aMoved, portAB, "a-new-nat-port");
        var bMoved = await ReceiveAsync(b, 1000);
        That(bMoved.Received && Encoding.UTF8.GetString(bMoved.Data) == "a-new-nat-port",
            "同IP成员NAT换源端口时有向腿零丢包平滑切换");
        Send(b, portBA, "b-reply-to-new-nat");
        var aMovedGot = await ReceiveAsync(aMoved, 1000);
        That(aMovedGot.Received && Encoding.UTF8.GetString(aMovedGot.Data) == "b-reply-to-new-nat" && aMovedGot.Source?.Port == portAB,
            "B的回包立即路由到A的新NAT源端口");

        // C 离队后仅回收 C 的4条腿，A与B之间的有向腿继续正常工作不断流。
        relay.Release(group, 30);
        Send(aMoved, portAB, "after-c-left");
        var bStill = await ReceiveAsync(b, 1000);
        That(bStill.Received && Encoding.UTF8.GetString(bStill.Data) == "after-c-left",
            "其他队友离队不影响留存成员的有向中继");
        relay.Release(group, [10, 20]);
    }

    // 线上魔界大战/超时空多IP CGNAT、有向端口轮转冷却与队友残留包隔离专项。
    static async Task RunDirectedRotationAndCgnatAsync()
    {
        That(PartyRelayService.IsSameCarrierPool(IPAddress.Parse("198.51.100.160"), IPAddress.Parse("198.51.100.96")),
            "同运营商/16 CGNAT地址池应判定为同一出口族");
        That(!PartyRelayService.IsSameCarrierPool(IPAddress.Parse("198.51.100.160"), IPAddress.Parse("203.0.113.229")),
            "跨运营商公网IP不能误判为同一CGNAT池");
        That(!PartyRelayService.IsSameCarrierPool(IPAddress.Loopback, IPAddress.Parse("127.0.0.2")),
            "回环地址保持严格相等");

        using var relay = new RelayFixture(poolSize: 6);
        relay.Service.Observe(1, IPAddress.Loopback);
        relay.Service.Observe(2, IPAddress.Loopback);
        using var a = Client();
        using var b = Client();
        var partyOne = PartyRelayGroup.Party(91);
        var viewA1 = relay.Service.Rewrite(partyOne, 1, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        var viewB1 = relay.Service.Rewrite(partyOne, 2, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        ushort port1AB = EndpointOf(viewA1.Single(r => r.Actor == 2)).Port;
        ushort port1BA = EndpointOf(viewB1.Single(r => r.Actor == 1)).Port;

        // 释放第一队后立即创建第二队，有向模式应轮转分配新端口，避免旧客户端残留包立即撞入新队。
        relay.Service.Release(partyOne, [1, 2]);
        var partyTwo = PartyRelayGroup.Party(92);
        var viewA2 = relay.Service.Rewrite(partyTwo, 1, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        var viewB2 = relay.Service.Rewrite(partyTwo, 2, [Row(1, LocalPort(a)), Row(2, LocalPort(b))], null);
        ushort port2AB = EndpointOf(viewA2.Single(r => r.Actor == 2)).Port;
        ushort port2BA = EndpointOf(viewB2.Single(r => r.Actor == 1)).Port;
        That(port2AB != port1AB && port2AB != port1BA && port2BA != port1AB && port2BA != port1BA,
            "有向模式释放后新队伍轮转分配未冷却的新端口");

        // 同队另一成员的已学习(IP:Port)发往队友腿时必须被拒绝，不能串槽劫持。
        Send(a, port2AB, "a-leg-learn");
        await Task.Delay(50);
        Send(b, port2BA, "b-leg-learn");
        That((await ReceiveAsync(b, 1000)).Received, "第二队新端口双向首包正常送达");
        That((await ReceiveAsync(a, 1000)).Received, "第二队反向首包正常送达");
        await DrainAsync(a);
        await DrainAsync(b);
        Send(a, port2BA, "cross-leg-from-a");
        That(!(await ReceiveAsync(a, 200)).Received && !(await ReceiveAsync(b, 200)).Received,
            "队友A向B专属腿发送误路由包时被拒绝且不触发串槽");
        relay.Service.Release(partyTwo, [1, 2]);
    }

    static List<JsonElement> Logged(string path, string kind)
    {
        var details = new List<JsonElement>();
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
}
