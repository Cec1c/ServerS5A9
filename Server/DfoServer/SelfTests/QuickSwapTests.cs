using System.Buffers.Binary;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory;
using DfoServer.Game.Inventory.Models;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Towns;
using DfoServer.Network.Builders.Inventory;
using DfoServer.Persistence;
using Microsoft.Data.Sqlite;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing.Inventory;

internal static class QuickSwapTests
{
    public static void Run(string path)
    {
        if (File.Exists(path)) throw new IOException("测试需要新的夹具文件");
        int start = Count;
        byte[] bytes = new byte[24];
        "CFQ1"u8.CopyTo(bytes);
        bytes[4] = 2;
        bytes[6] = 5;
        bytes[7] = 5;
        bytes[8] = 19;
        bytes[12] = 22;
        bytes[16] = 97;
        bytes[18] = 7;
        var req = QuickSwapRequest.Parse(bytes)!.Value;
        That(req.Argument == 0x70061 && req.Profile == 5, "小键盘组合键保留");
        bytes[23] = 1;
        That(QuickSwapRequest.Parse(bytes) == null, "拒绝非零保留字段");
        bytes[23] = 0;
        bytes[7] = 6;
        That(QuickSwapRequest.Parse(bytes) == null, "拒绝第七套方案");

        var repo = new CharacterRepository(path);
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "INSERT INTO accounts(account_id,salt,password_hash,iterations,revision) VALUES('swap-test',X'1234',X'4567',100000,1)";
            sql.ExecuteNonQuery();
        }
        var owners = new AccountOwners();
        using var owner = owners.Acquire("swap-test", () => {});
        var place = new Location(38, 1, 450, 234);
        var c = repo.Create(owner, new("SwapTest", place, place));
        var other = repo.Create(owner, new("SwapOther", place, place));
        var sword = new InventoryItem(1, new(InventoryListType.Equipment, 12), new(101, ItemKind.Equipment, 7));
        var pet = new InventoryItem(2, new(InventoryListType.Equipment, 26), new(102, ItemKind.Creature, 2)) { Creature = new() };
        InventorySnapshot worn = new([pet, sword]);
        var profiles = repo.QuickSwap(owner, c, req with { Action = 1, Argument = 0 }, QuickSwapPackets.Capture(worn, 50));
        That(profiles[5].Items.Length == 2 && profiles[5].Items[0].Part == 12, "保存排序及宠物");
        profiles = repo.QuickSwap(owner, c, req, null);
        byte[] body = QuickSwapPackets.Reply(req, c.Id, profiles, worn, 50, true);
        That(body.Length == 512 && body.AsSpan(0, 4).SequenceEqual("CFR1"u8) && body[8] == 19 && body[12] == 22 &&
            BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(46)) == 2 &&
            BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(404)) == req.Argument, "回执身份与第六页计数、键位");
        QuickSwapPackets.WriteActor(body, c, 53);
        That(body[142] == 2 && body[236] == 53 && body[144] == c.Level &&
            System.Text.Encoding.Unicode.GetString(body, 160, c.Name.Length * 2) == c.Name, "本人首击前零值行与跨房轮次资料");
        var resolve = req with { Action = 2, Argument = 0 };
        int Status(InventorySnapshot inv) => BinaryPrimitives.ReadUInt16LittleEndian(QuickSwapPackets.Reply(resolve, c.Id, profiles, inv, 50, false).AsSpan(20));
        That(Status(worn) == 0, "原件已装备");
        var bag = sword with { Position = new(InventoryListType.Main, 20), Core = sword.Core with { Durability = 5 } };
        That(Status(new([bag])) == 1 && Status(new([bag with { Core = bag.Core with { EnchantCardId = 10 } }])) == 3, "忽略耐久，区分附魔");
        That(Status(new([bag, bag with { Uid = 3, Position = new(InventoryListType.Main, 21) }])) == 4, "同指纹歧义");
        That(Status(new([bag with { Core = bag.Core with { ExpireTime = 49 } }])) == 3, "过期实例跳过");
        That(QuickSwapPackets.Reply(req with { Action = 1 }, c.Id, profiles, worn, 50, false)[20] == 2, "副本禁存");
        var reopened = new CharacterRepository(path);
        That(reopened.QuickSwap(owner, c, resolve, null)[5].Key == req.Argument, "重开数据库保留方案");
        That(reopened.QuickSwap(owner, other, resolve, null)[5].Items.Length == 0, "同账号角色隔离");
        Reject<InvalidOperationException>(() => reopened.QuickSwap(owner, c with { Revision = c.Revision + 1 }, req, null), "过期版本拒绝");
        var cleared = repo.QuickSwap(owner, c, req with { Action = 3, Argument = 0 }, null);
        That(cleared[5].Key == 0 && cleared[5].Items.Length == 0, "清空方案及快捷键");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "DROP TABLE character_quick_swap; PRAGMA user_version=220";
            command.ExecuteNonQuery();
        }
        var upgraded = new CharacterRepository(path);
        That(upgraded.QuickSwap(owner, c, resolve, null).All(p => p.Key == 0 && p.Items.Length == 0),
            "v220升级保留角色且六页初始为空");
        using (var foreignOwner = owners.Acquire("swap-other", () => {}))
            Reject<InvalidOperationException>(() => upgraded.QuickSwap(foreignOwner, c, req, null), "其他账号不可写入");
        Console.WriteLine($"PASS {Count - start} 一键换装协议、实例解析、持久化断言");
    }
}
