using System.Buffers.Binary;
using System.Net;
using DfoServer.Game.Accounts;
using DfoServer.Game.Auth;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Towns;
using DfoServer.Network;
using DfoServer.Network.Handlers.Inventory;
using DfoServer.Network.Protocol;
using DfoServer.Persistence;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing.Inventory;

internal static class GrowthTicketTests
{
    static readonly InventorySlot Bag = new(InventoryListType.Main, 49);
    static readonly InventorySlot Target = new(InventoryListType.Main, 50);
    static readonly InventorySlot Weapon = new(InventoryListType.Equipment, 12);

    static ItemTemplate Definition(int id) => new(id, ItemKind.Equipment, 12, 95, 40, 1, 10, 4, 95,
        "[account]", ushort.MaxValue, 0, "测试装备");

    static InventoryItem Item(int id, InventorySlot slot, byte level = 0, byte attribute = 0) =>
        new(0, slot, new(id, ItemKind.Equipment, 1)
        {
            Attr = (byte)(0xA0 | level), Durability = 40, AmplifyType = attribute,
            AmplifyValue = (ushort)(attribute == 0 ? 0 : 9)
        });

    public static async Task Run(string path)
    {
        var growth = new GrowthTicketService(Definition, (_, _) => true, (_, _) => 12);
        var place = new Location(38, 1, 450, 234);
        var towns = new TownCatalog(new(), place, place, new(0, [], []), [], new Dictionary<uint, uint[]>());
        var repository = new CharacterRepository(path);
        const string account = "growthtest";
        new AuthenticationService(new AuthenticationRepository(path)).Create(account, LoginCredentials.DevelopmentDigest);
        using var owner = new AccountOwners().Acquire(account, () => { });
        var created = repository.Create(owner, new("GrowthTest", place, place)
        {
            Inventory = new([Item(990033101, Bag, 3, 3), Item(101040485, Weapon), Item(31440, Target, 1)])
        });
        var session = new GameSession(repository, towns, owner);
        session.Select(created.Slot);
        session.MarkReady();
        var before = session.Selected!;
        var originalWeapon = before.Inventory.Find(Weapon)!;
        var originalTarget = before.Inventory.Find(Target)!;
        using var stop = new CancellationTokenSource();
        using var stream = new MemoryStream();
        var sent = new List<Packet>();
        await using var sender = new GameConnectionSender(owner, stream, stop, 0,
            (kind, opcode, _, body, _) => sent.Add(new(kind, opcode, body.ToArray())));
        var context = new GameConnectionContext(new(1, IPAddress.Loopback, stream, stop), owner, session, sender);
        var commands = new GameCommandRegistry();
        new InventoryHandler(null!, new(null!, null!, null!), growth: growth).Register(commands);
        commands.Seal();

        async Task<byte[]> Open(string hex, byte destination, byte status)
        {
            sent.Clear();
            await commands.DispatchAsync(context, new(1, 19, Convert.FromHexString(hex)));
            That(sent is [{ Kind: 1, Opcode: 19 }, { Kind: 0, Opcode: 0x7F20 }], "结束穿戴请求后才发成长券预览");
            Bytes(sent[0].Body, [0, 0xB4, 0, 0, destination], "源和目标容器均以失败路径解锁");
            byte[] body = sent[1].Body;
            That(body.Length == 5424 && body.AsSpan(0, 4).SequenceEqual("GTS1"u8) &&
                BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(6)) == status, "成长券预览状态");
            That(ReferenceEquals(before, session.Selected), "预览期间保持当前角色及武器快照");
            return body;
        }

        const string first = "003100CDB4023B01000000030C0065C1050600000000FFFFFFFF0000";
        await Open(first, 3, 0);
        await Open("00310065C1050601000000030C00CDB4023B00000000FFFFFFFF0000", 3, 1);
        await Open("003100CDB4023B01000000110C000000000000000000FFFFFFFF0000", 17, 0);
        byte[] preview = await Open(first, 3, 0);
        That(preview[10] == 1 && preview[48] == Target.Index && preview[36] == Bag.Index &&
            preview[38] == 3 && preview[39] == 3, "预览保留原券格、等级、增幅属性和唯一候选");
        byte[] query = new byte[32];
        "GTQ1"u8.CopyTo(query);
        query[4] = query[6] = 1;
        query[8] = (byte)Target.Index;
        preview.AsSpan(16, 16).CopyTo(query.AsSpan(16));
        var confirm = new Packet(1, 0x7F20, query);
        sent.Clear();
        await commands.DispatchAsync(context, confirm);
        That(sent is [{ Kind: 0, Opcode: 14 }, { Kind: 0, Opcode: 0x7F20 }] && sent[1].Body[6] == 3,
            "提交后先更新背包再发成功结果");
        Bytes(sent[0].Body.AsSpan(0, 9), [0, 2, 0, 49, 0, 0xFF, 0xFF, 0xFF, 0xFF],
            "双格差量以背包 49 格的删除哨兵起始");
        var saved = repository.List(owner).Single();
        That(saved.Inventory.Find(Bag) is null && saved.Inventory.Find(Weapon) == originalWeapon &&
            saved.Inventory.Find(Target) == (originalTarget with
            { Core = originalTarget.Core with { Attr = 0xA3, AmplifyType = 3, AmplifyValue = 12 } }),
            "冷读只消耗源券并改写目标，穿戴武器及目标 UID 保留");
        sent.Clear();
        await commands.DispatchAsync(context, confirm);
        That(sent.Count == 0 && repository.List(owner).Single().Revision == saved.Revision, "重放确认静默且不重复提交");

        foreach (int id in Enumerable.Range(990033101, 5))
        foreach (byte type in new byte[] { 0, 1, 2, 3, 4 })
        {
            var ticket = Item(id, Bag, 3, type) with { Uid = 1 };
            var target = Item(31440, Target, 1) with { Uid = 2 };
            Character character = before with { Inventory = new([ticket, target]) };
            var view = growth.Open(character, ticket, 0)!;
            var after = growth.Apply(character, view, Target.Index, 1).Plan!.After;
            That(after.Items is [{ Core.Upgrade: 3 } applied] && applied.Uid == target.Uid &&
                applied.Core.AmplifyType == type && applied.Core.AmplifyValue == (type == 0 ? 0 : 12),
                $"模板 {id} 按实例属性 {type} 转移并消耗");
        }
    }
}
