using DfoServer.Development.Dungeons;
using DfoServer.Game.Accounts;
using DfoServer.Game.Auth;
using DfoServer.Development;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace DfoServer;

internal sealed record ServerOptions
{
    public string ListenAddress { get; init; } = "127.0.0.1";
    public string AdvertisedAddress { get; init; } = "127.0.0.1";
    public int ChannelPort { get; init; } = 23100;
    public int GamePort { get; init; } = 23101;
    // Native 独立传输监听；0 由系统分配，实际端口通过 LOGIN 端点返回。
    public int NativePort { get; init; }
    public int ChannelEntryPortBase { get; init; }
    // 0 表示关闭。监听固定在 127.0.0.1，不跟随 ListenAddress。
    public int GmPort { get; init; }
    // 嵌入服务进程的 GM 网页站点；0 表示关闭。监听随 ListenAddress，管理路由默认仅接受本机来源。
    public int GmWebPort { get; init; }
    // GM 令牌门（--gm-token / S5A9_GM_TOKEN）：配置后远端凭令牌访问 /gm/* 与 /api/*，未配置时保持仅本机。
    // 令牌只放请求头 X-GM-Token、Cookie 或查询串 k；本机回环来源仍免令牌，Host 端口、Origin 与 X-GM-Request 不变。
    public string? GmToken { get; init; }
    // 充值页独立于管理开关，正式启动默认HTTP23104；测试可分配隔离端口。
    public int RechargeWebPort { get; init; } = 23104;
    // Public self-service registration is opt-in and HTTPS-only.
    public int RegistrationPort { get; init; }
    public string? RegistrationCertificate { get; init; }
    public bool AutoRegister { get; init; } = true;
    public int PacketHttpPort { get; init; }
    public string PvfPath { get; init; } = Path.Combine(AppContext.BaseDirectory, "Data", "Pvf", "Script.pvf");
    public string DataDirectory { get; init; } = Path.Combine(AppContext.BaseDirectory, "Data");
    // 持久化存储引擎：默认 Sqlite（保留本地开发/单测零配置启动），生产可切换 MariaDb 并行 InnoDB 行锁。
    public StorageProvider StorageProvider { get; init; } = StorageProvider.Sqlite;
    public string? MariaDbConnectionString { get; init; }
    public MariaDbSchemaCheckMode MariaDbSchemaCheck { get; init; } = MariaDbSchemaCheckMode.AutoInit;
    // 显示几何资源独立于存档；未指定时沿用既有Data目录布局。
    public string? DisplayWorldPath { get; init; }
    public string EffectiveDisplayWorldPath => DisplayWorldPath ?? Path.Combine(DataDirectory, "DisplayCompat.world.json");
    public string LogDirectory { get; init; } = Path.Combine(AppContext.BaseDirectory, "Logs");
    public bool FileLogsEnabled { get; init; }
    public string ResourcesDirectory { get; init; } = Path.Combine(AppContext.BaseDirectory, "Resources");
    public string LauncherSession { get; init; } = "";
    public string LogicalRoot { get; init; } = "";
    public string? PacketCaptureDirectory { get; init; }
    public string DevelopmentAccount => LoginCredentials.DevelopmentAccount;
    public DuplicateLoginPolicy DuplicateLoginPolicy => DuplicateLoginPolicy.ReplaceExisting;
    public DungeonEntryProbeMode DevelopmentDungeonEntryProbe { get; init; }
    // 拍卖行搜索应答的记录布局探针；null = 关闭（186/187 走真实挂牌数据）。见 Development/Auction/AuctionProbe.cs。
    public string? DevelopmentAuctionProbe { get; init; }
    // 开发用拍卖行种子条数；0 = 不种子（默认）。表内已有挂牌时不再写入。见 Game/Auction/AuctionService.cs。
    public int AuctionSeedCount { get; init; }
    // 瞬间移动药剂地下城入口限制；默认 Open 开放全部入口，Pvf 恢复药剂 `[int data]` 白名单。见 Game/Town/Teleport.cs。
    public Game.Town.TeleportPotionGateMode TeleportPotionGates { get; init; }
    // 每周地下城信息下发；默认 Slots（就绪后回读配置并下发721/720），Full 另发719，Off 回退旧行为。
    public Game.Adventure.AdventureWeeklyMode AdventureWeekly { get; init; } = Game.Adventure.AdventureWeeklyMode.Slots;
    public int SessionTtlSeconds { get; init; } = 300;
    // 自制累计赠礼页面协议独立开关，不改变活动购买资格。
    public bool EnablePromotionPage { get; init; }
    // 星河裂缝运行开关；默认关闭，开启后由 Runtime 显式装配活动目录、商店门禁和 10005 状态。
    public bool EpicRoad2019Enabled { get; init; }
    // 2019愚人节城镇跳跃；官方长期开启 noti 0x06AB，本服默认开启（启动器参数固定，不传参也生效），
    // 进入任一城镇场景下发 townJump=1、离开城镇/迁场补发 0；如需关闭用 --town-jump Off。
    public bool TownJumpEnabled { get; init; } = true;
    // 网吧身份默认开启；--pc-room Off 显式关闭（等价数据目录 pc-room.json {"enabled":false}），On 强制开启。
    public bool? PcRoomEnabled { get; init; }
    // 组队UDP中转：每支队伍/每个决斗房间共用一个UDP端口，客户端只连服务器即可互相收发。
    public bool PartyRelayEnabled { get; init; } = true;
    public DfoServer.Network.Relay.PartyRelayMode PartyRelayMode { get; init; } = DfoServer.Network.Relay.PartyRelayMode.InProcess;
    public string? PartyRelayEndpoint { get; init; }
    public int PartyRelayControlTimeoutMs { get; init; } = 200;
    public int PartyRelayBasePort { get; init; } = 23200;
    public int PartyRelayPoolSize { get; init; } = 64;
    // 同一公网IP下成员静默超过该秒数后，允许把该成员重绑到新的NAT来源；0 关闭重绑。
    public int PartyRelayRebindTimeoutSeconds { get; init; } = 60;
    // 中转对外宣称的服务器IPv4；未配置时沿用AdvertisedAddress，connection模式用每条连接的本地地址。
    public string? PublicAddress { get; init; }
    // 本服模拟装备奖励独立开关；活动与此开关同时开启才装配。
    public bool EpicRoad2019SimulatedDropsEnabled { get; init; }
    // 普通副本加载后只读独立宿主资格探测；默认 Off，不改变入场、权威或结算。
    public bool EnableHostedDungeonEligibility { get; init; }
    public string? HostedDungeonEligibilityHost { get; init; }
    // 显式稳定季标识；未配置时不装配等级奖励模块。
    public string? BattlePassSeasonKey { get; init; }
    public DateTimeOffset? BattlePassSeasonStart { get; init; }
    // 超时空漩涡进图是否要求自研 0x7FF3 对象键租约握手：原生 DNF95 客户端不实现 0x7FF3，默认 false 直接进图；仅专线自测显式开启。
    public bool RequireFiendwarKeyLease { get; init; }
    public string ProtocolVersion => "matched-client";

    static bool OnOff(string value, string name) => value switch
    {
        "On" => true,
        "Off" => false,
        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
    };

    public static ServerOptions Load(IReadOnlyDictionary<string, string>? arguments = null)
    {
        var value = new ServerOptions();
        if ((arguments is null || !arguments.ContainsKey("--auto-register")) &&
            Environment.GetEnvironmentVariable("S5A9_AUTO_REGISTER") is { } autoRegister)
            value = value with { AutoRegister = OnOff(autoRegister, "S5A9_AUTO_REGISTER") };
        if ((arguments is null || !arguments.ContainsKey("--registration-port")) &&
            Environment.GetEnvironmentVariable("S5A9_REGISTRATION_PORT") is { } registrationPort)
            value = value with { RegistrationPort = Number(registrationPort, "S5A9_REGISTRATION_PORT") };
        if ((arguments is null || !arguments.ContainsKey("--registration-certificate")) &&
            Environment.GetEnvironmentVariable("S5A9_REGISTRATION_CERTIFICATE") is { } registrationCertificate)
            value = value with { RegistrationCertificate = !string.IsNullOrWhiteSpace(registrationCertificate)
                ? StoragePath(registrationCertificate, "S5A9_REGISTRATION_CERTIFICATE")
                : throw new InvalidDataException("S5A9_REGISTRATION_CERTIFICATE 不能为空") };
        if (arguments is not null)
        {
            if (arguments.TryGetValue("--server-ip", out string? address))
            {
                address = ResolveServerIp(address);
                value = value with { AdvertisedAddress = address,
                    ListenAddress = address == "connection" || !IPAddress.IsLoopback(IPAddress.Parse(address)) ? "0.0.0.0" : address };
            }
            foreach (var (name, argument) in arguments)
            {
                value = name switch
                {
                    "--server-ip" => value,
                    "--log-dir" => value with { LogDirectory = StoragePath(argument, name) },
                    "--file-logs" => value with { FileLogsEnabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--resources-dir" => value with { ResourcesDirectory = StoragePath(argument, name) },
                    "--launcher-session" => value with { LauncherSession = Guid.TryParseExact(argument, "N", out _) ? argument : throw new InvalidDataException(name + " 必须为 N 格式启动代次") },
                    "--logical-root" => value with { LogicalRoot = StoragePath(argument, name) },
                    "--listen-ip" => value with { ListenAddress = argument },
                    "--channel-port" => value with { ChannelPort = Number(argument, name) },
                    "--game-port" => value with { GamePort = Number(argument, name) },
                    "--native-port" => value with { NativePort = Number(argument, name) },
                    "--channel-entry-port-base" => value with { ChannelEntryPortBase = Number(argument, name) },
                    "--gm-port" => value with { GmPort = Number(argument, name) },
                    "--gm-web-port" => value with { GmWebPort = Number(argument, name) },
                    "--gm-token" => value with { GmToken = GmTokenValue(argument, name) },
                    "--recharge-web-port" => value with { RechargeWebPort = Number(argument, name) },
                    "--registration-port" => value with { RegistrationPort = Number(argument, name) },
                    "--auto-register" => value with { AutoRegister = OnOff(argument, name) },
                    "--registration-certificate" => value with { RegistrationCertificate = StoragePath(argument, name) },
                    "--packet-http-port" => value with { PacketHttpPort = Number(argument, name) },
                    "--pvf-path" => value with { PvfPath = StoragePath(argument, name) },
                    "--data-dir" => value with { DataDirectory = StoragePath(argument, name) },
                    "--storage-provider" => value with { StorageProvider = Mode<StorageProvider>(argument, name) },
                    "--mariadb-connection-string" => value with { MariaDbConnectionString = !string.IsNullOrWhiteSpace(argument) ? argument.Trim() : throw new InvalidDataException(name + " 不能为空") },
                    "--mariadb-schema-check" => value with { MariaDbSchemaCheck = Mode<MariaDbSchemaCheckMode>(argument, name) },
                    "--display-world-path" => value with { DisplayWorldPath = StoragePath(argument, name) },
                    "--session-ttl" => value with { SessionTtlSeconds = Number(argument, name) },
                    "--battle-pass-start" => value with { BattlePassSeasonStart = BattlePassStart(argument, name) },
                    "--battle-pass-season" => value with { BattlePassSeasonKey = !string.IsNullOrWhiteSpace(argument) && argument == argument.Trim()
                        ? argument : throw new InvalidDataException(name + " 必须为非空且无首尾空白的稳定赛季标识") },
                    "--promotion-page" => value with { EnablePromotionPage = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--epic-road-2019" => value with { EpicRoad2019Enabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--epic-road-2019-simulated-drops" => value with { EpicRoad2019SimulatedDropsEnabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--town-jump" => value with { TownJumpEnabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--pc-room" => value with { PcRoomEnabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--party-relay" => value with { PartyRelayEnabled = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--party-relay-mode" => value with { PartyRelayMode = Mode<DfoServer.Network.Relay.PartyRelayMode>(argument, name) },
                    "--party-relay-endpoint" => value with { PartyRelayEndpoint = PartyRelayEndpointValue(argument, name) },
                    "--party-relay-control-timeout-ms" => value with { PartyRelayControlTimeoutMs = Number(argument, name) },
                    "--party-relay-base-port" => value with { PartyRelayBasePort = Number(argument, name) },
                    "--party-relay-pool" => value with { PartyRelayPoolSize = Number(argument, name) },
                    "--party-relay-rebind-timeout" => value with { PartyRelayRebindTimeoutSeconds = Number(argument, name) },
                    "--public-address" => value with { PublicAddress = PublicAddressValue(argument, name) },
                    "--hosted-dungeon-eligibility" => value with { EnableHostedDungeonEligibility = argument switch
                    {
                        "Off" => false,
                        "On" => true,
                        _ => throw new InvalidDataException(name + " 必须为 Off 或 On")
                    } },
                    "--hosted-dungeon-eligibility-host" => value with { HostedDungeonEligibilityHost = StoragePath(argument, name) },
                    "--dungeon-entry-probe" => value with { DevelopmentDungeonEntryProbe = Mode<DungeonEntryProbeMode>(argument, name) },
                    "--auction-probe" => value with { DevelopmentAuctionProbe = argument },
                    "--auction-seed" => value with { AuctionSeedCount = Number(argument, name) },
                    "--teleport-potion-gates" => value with { TeleportPotionGates = Mode<Game.Town.TeleportPotionGateMode>(argument, name) },
                    "--adventure-weekly" => value with { AdventureWeekly = Mode<Game.Adventure.AdventureWeeklyMode>(argument, name) },
                    _ => throw new InvalidDataException("未知运行参数：" + name)
                };
            }
        }
        // 环境变量只作为未显式传参时的默认值：命令行 --gm-token 优先，避免部署脚本与命令行互相覆盖。
        if (arguments is null || !arguments.ContainsKey("--gm-token"))
        {
            if (Environment.GetEnvironmentVariable("S5A9_GM_TOKEN") is { } environmentToken && environmentToken.Trim().Length > 0)
                value = value with { GmToken = GmTokenValue(environmentToken, "S5A9_GM_TOKEN") };
        }
        if (arguments is null || !arguments.ContainsKey("--mariadb-connection-string"))
        {
            if (Environment.GetEnvironmentVariable("S5A9_MARIADB_CONNECTION") is { } envCs && envCs.Trim().Length > 0)
                value = value with { MariaDbConnectionString = envCs.Trim() };
        }
        if (value.StorageProvider == StorageProvider.MariaDb && string.IsNullOrWhiteSpace(value.MariaDbConnectionString))
            throw new InvalidDataException("--storage-provider MariaDb 需要配置 --mariadb-connection-string 或环境变量 S5A9_MARIADB_CONNECTION");
        if (!IPAddress.TryParse(value.ListenAddress, out var listen) || listen.AddressFamily != AddressFamily.InterNetwork)
            throw new InvalidDataException("Invalid server IPv4 address");
        if (value.ChannelPort is < 1 or > 65535 || value.GamePort is < 1 or > 65535 || value.GamePort == value.ChannelPort ||
            value.ChannelEntryPortBase is < 0 or > 65535 ||
            value.ChannelEntryPortBase != 0 && new[] { value.ChannelPort, value.GamePort, value.GmPort, value.PacketHttpPort, value.RegistrationPort }.Contains(value.ChannelEntryPortBase) ||
            value.GmPort is < 0 or > 65535 || value.GmPort != 0 && (value.GmPort == value.ChannelPort || value.GmPort == value.GamePort) ||
            value.PacketHttpPort is < 0 or > 65535 || value.PacketHttpPort != 0 &&
                new[] { value.ChannelPort, value.GamePort, value.GmPort }.Contains(value.PacketHttpPort))
            throw new InvalidDataException("Invalid endpoint configuration");
        if (value.GmWebPort is < 0 or > 65535 || value.GmWebPort != 0 &&
            new[] { value.ChannelPort, value.GamePort, value.GmPort, value.PacketHttpPort, value.RegistrationPort }.Contains(value.GmWebPort) ||
            value.GmWebPort != 0 && value.ChannelEntryPortBase != 0 && value.GmWebPort == value.ChannelEntryPortBase)
            throw new InvalidDataException("Invalid GM web port configuration");
        if (value.NativePort is < 0 or > 65535 || value.NativePort != 0 &&
            (new[] { value.ChannelPort, value.GamePort, value.GmPort, value.GmWebPort, value.PacketHttpPort, value.RegistrationPort }.Contains(value.NativePort) ||
             value.ChannelEntryPortBase != 0 && value.NativePort == value.ChannelEntryPortBase))
            throw new InvalidDataException("Invalid native port configuration");
        if (value.RechargeWebPort is < 1 or > 65535 ||
            new[] {value.ChannelPort,value.GamePort,value.NativePort,value.GmPort,value.PacketHttpPort,value.RegistrationPort}.Contains(value.RechargeWebPort) ||
            value.ChannelEntryPortBase != 0 && value.ChannelEntryPortBase == value.RechargeWebPort)
            throw new InvalidDataException("Invalid recharge web port configuration");
        if (value.RegistrationPort is < 0 or > 65535 || value.RegistrationPort != 0 &&
            (string.IsNullOrWhiteSpace(value.RegistrationCertificate) ||
             new[] { value.ChannelPort, value.GamePort, value.NativePort, value.GmPort, value.GmWebPort, value.RechargeWebPort, value.PacketHttpPort }.Contains(value.RegistrationPort)) ||
            value.RegistrationPort != 0 && value.ChannelEntryPortBase == value.RegistrationPort)
            throw new InvalidDataException("Invalid registration HTTPS configuration");
        // 组队UDP中转端口池必须落在合法端口范围；关闭时仍校验，避免切换开关后静默使用坏配置。
        // 上限放宽至 4096 以配合独立边车扩容，生产默认仍为 30000-30127（128 端口）。
        if (value.PartyRelayPoolSize is < 1 or > 4096 ||
            value.PartyRelayBasePort is < 1 or > 65535 ||
            value.PartyRelayBasePort + value.PartyRelayPoolSize - 1 > 65535)
            throw new InvalidDataException("Invalid party relay port configuration");
        if (value.PartyRelayControlTimeoutMs is < 20 or > 10_000)
            throw new InvalidDataException("--party-relay-control-timeout-ms 必须在 20..10000 之间");
        if (value.PartyRelayRebindTimeoutSeconds is < 0 or > 86_400)
            throw new InvalidDataException("--party-relay-rebind-timeout 必须在 0..86400 之间（0 关闭重绑）");
        // 中继段不能与任何固定监听端口重叠，否则中继先绑定成功后对应监听才失败，启动崩在监听阶段。
        int relayLastPort = value.PartyRelayBasePort + value.PartyRelayPoolSize - 1;
        var relayConflicts = new (string Name, int Port)[]
            {
                ("ChannelPort", value.ChannelPort), ("GamePort", value.GamePort), ("GmPort", value.GmPort),
                ("GmWebPort", value.GmWebPort), ("RechargeWebPort", value.RechargeWebPort), ("NativePort", value.NativePort),
                ("PacketHttpPort", value.PacketHttpPort), ("RegistrationPort", value.RegistrationPort), ("ChannelEntryPortBase", value.ChannelEntryPortBase)
            }
            .Where(row => row.Port > 0 && row.Port >= value.PartyRelayBasePort && row.Port <= relayLastPort)
            .GroupBy(row => row.Port)
            .OrderBy(group => group.Key)
            .Select(group => $"{string.Join("/", group.Select(row => row.Name).Distinct())}={group.Key}")
            .ToArray();
        if (relayConflicts.Length != 0)
            throw new InvalidDataException(
                $"组队UDP中转端口区间 [{value.PartyRelayBasePort}, {relayLastPort}] 与已用端口 " +
                $"{string.Join("、", relayConflicts)} 冲突；请调整 --party-relay-base-port/--party-relay-pool 或对应监听端口。");
        // 种子逐条写库并在启动时构造条目快照，必须有上限；0 表示不种子。
        if (value.AuctionSeedCount > 10_000)
            throw new InvalidDataException("--auction-seed 必须在 0..10000 之间");
        try
        {
            new AuthenticationSettings(value.DuplicateLoginPolicy, value.SessionTtlSeconds, value.ProtocolVersion).Validate();
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Invalid authentication configuration", error);
        }
        if (value.BattlePassSeasonStart is not null && value.BattlePassSeasonKey is null)
            throw new InvalidDataException("--battle-pass-start 需要显式 --battle-pass-season");
        if ((value.LauncherSession.Length > 0) != (value.LogicalRoot.Length > 0))
            throw new InvalidDataException("--launcher-session 与 --logical-root 必须同时指定");
        return value;
    }

    static DateTimeOffset BattlePassStart(string argument, string name) =>
        DateTimeOffset.TryParseExact(argument,
            ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
             "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result)
            ? result : throw new InvalidDataException(name + " 必须为含时区的ISO8601时刻");

    static int Number(string argument, string name) => int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out int result)
        ? result : throw new InvalidDataException(name + " 必须为非负整数");

    static string StoragePath(string argument, string name)
    {
        try { return Path.GetFullPath(argument, AppContext.BaseDirectory); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidDataException(name + " 路径无效", error);
        }
    }

    static T Mode<T>(string argument, string name) where T : struct, Enum =>
        Enum.GetNames<T>().Contains(argument, StringComparer.Ordinal) && Enum.TryParse<T>(argument, out var result)
            ? result : throw new InvalidDataException(name + " 模式无效");

    static string PartyRelayEndpointValue(string argument, string name)
    {
        string trimmed = argument.Trim();
        if (trimmed.StartsWith("unix://", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Length <= "unix://".Length)
                throw new InvalidDataException(name + " unix:// 路径不能为空");
            return trimmed;
        }
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp &&
            !string.IsNullOrWhiteSpace(uri.Host) && uri.Port is >= 1 and <= 65535)
            return trimmed;
        throw new InvalidDataException(name + " 必须为 unix://<path> 或 http://<host>:<port>");
    }

    static string PublicAddressValue(string argument, string name)
    {
        if (!IPAddress.TryParse(argument, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork ||
            parsed.Equals(IPAddress.Any) || parsed.Equals(IPAddress.Broadcast) ||
            parsed.GetAddressBytes()[0] is >= 224)
            throw new InvalidDataException(name + " 必须为单播 IPv4");
        return parsed.ToString();
    }

    // GM 令牌须为 URL 安全字符，避免请求头、Cookie 与查询串之间出现转义歧义。
    static string GmTokenValue(string argument, string name) =>
        Regex.IsMatch(argument, "^[A-Za-z0-9._~-]{8,128}$") ? argument
            : throw new InvalidDataException(name + " 必须为 8–128 个 URL 安全字符（字母、数字、. _ ~ -）");

    static string ResolveServerIp(string argument)
    {
        if (argument == "connection")
            return argument;
        if (argument == "auto")
        {
            argument = NetworkInterface.GetAllNetworkInterfaces()
                .Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .OrderByDescending(network => network.GetIPProperties().GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork))
                .SelectMany(network => network.GetIPProperties().UnicastAddresses)
                .Select(address => address.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address) && !address.ToString().StartsWith("169.254.", StringComparison.Ordinal))?.ToString()
                ?? throw new InvalidDataException("无法检测本机 LAN IPv4，请显式指定 --server-ip");
        }
        if (!IPAddress.TryParse(argument, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork || parsed.Equals(IPAddress.Any) || parsed.Equals(IPAddress.Broadcast))
            throw new InvalidDataException("--server-ip 必须为可达的 IPv4、auto 或 connection");
        return parsed.ToString();
    }
}
