using static DfoServer.Testing.CashMileageTcpChecks;
using System.Buffers.Binary;
using System.Collections.Immutable;
using DfoServer.Game.Accounts;
using DfoServer.Game.Currency;
using DfoServer.Game.Characters;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.GameWorld.Items;
using DfoServer.Persistence;
using static DfoServer.Testing.TcpPeer;
using static DfoServer.Testing.TestCheck;

namespace DfoServer.Testing;

internal static partial class CashShopTcpTests
{
    // 此组使用独立商品和模板，未上架黑钻的资源也可走真实的购买、扣款和持久化逻辑。
    static void DiamondRules(TcpTestFixture fixture, TcpTestResources resources)
    {
        var assets = resources.ItemResources;
        var items = new ItemCatalog(resources.Archive, new Dictionary<int, string>(), new Dictionary<int, string>(), 0);
        var title = new ItemTemplate(26154, ItemKind.Equipment, 13, 1, 0, 1, 0, 0, 1, "[free]", ushort.MaxValue, 0, "测试称号")
            { Expiration = new(Days: 30) };
        items.PrefillTemplates(new Dictionary<int, ItemTemplate> { [title.Id] = title, [26155] = title with { Id = 26155 } });
        const string offer = "[premium]\n106954 26154 1 0 0 2000 0 0 0\n[/premium]\n";
        const string cera = "[buy only cera]\n26154\n[/buy only cera]";
        InventoryCashShopService Shop(string script) => new(items, CashShopCatalog.Parse(script),
            assets.GoldLimits, assets.EpicPieces, assets.Cargo) { IgnoreUsablePeriod = true };
        var service = Shop(offer + cera);
        var repo = new CharacterRepository(fixture.Database);
        var owners = new AccountOwners();
        using var owner = owners.Acquire("dia_rules", static () => { });
        var role = repo.Create(owner, new("DiaRules", resources.Towns.Room, resources.Towns.InitialReturn)
            { DungeonState = CharacterDungeonState.NewOrdinary });
        var cash = new CurrencyService(assets.GoldLimits);
        var buy = new CashShopPurchaseRequest(0, [new(106954, 0)]);
        foreach (var currency in new[] { CurrencyKind.TokenCera, CurrencyKind.HappyTokenCera, CurrencyKind.Cera })
            role = InventoryService.Commit(repo, owner, role, cash.Grant(role, currency, currency == CurrencyKind.Cera ? 1999 : 3000));
        That(!service.Buy(role, buy, out _).Accepted && repo.LoadCharacter(owner, 0).BlackDiamondExpiresAt == 0,
            "普通点券不足时不以代币补差");
        role = InventoryService.Commit(repo, owner, role, cash.Grant(role, CurrencyKind.Cera, 1));
        That(!service.Buy(role, new(0, [new(106954, 0), new(106954, 0)]), out _).Accepted &&
            !service.Buy(role, buy with { GiftMode = 1 }, out _).Accepted &&
            !service.Buy(role, buy with { CurrencyMode = 1 }, out _).Accepted, "拒绝多件、赠送和积分支付");
        That(!Shop(offer).Buy(role, buy, out _).Accepted &&
            !Shop(offer.Replace("2000", "1999") + cera).Buy(role, buy, out _).Accepted,
            "缺少仅点券标记或价格不匹配时拒绝");
        var ordinary = Shop(offer.Replace("26154", "26155")).Buy(role, buy, out _);
        That(ordinary.Accepted && ordinary.Plan!.After.AccountWallet.ContractExpiry(56) == 0,
            "相同商品号的普通商品仍按原有规则购买");
        var (start, end) = ItemSlotBoundService.Range(ItemKind.Equipment, role.Inventory);
        var full = role with { Inventory = role.Inventory with { Items = Enumerable.Range(start, end - start + 1)
            .Select(i => new InventoryItem(i, new(InventoryListType.Main, (short)i), new(26154, ItemKind.Equipment, 1)))
            .ToImmutableArray() } };
        That(service.Buy(full, buy, out _) is { Accepted: false, Plan: null }, "装备栏满时不扣费、不转邮件");
        long expiry = DateTimeOffset.UtcNow.AddDays(10).ToUnixTimeSeconds();
        repo.SetCardMembership(owner, role.Name, Game.Dungeons.CardMembershipKind.BlackDiamond, expiry);
        role = repo.LoadCharacter(owner, 0);
        var result = service.Buy(role, buy with { CurrencyMode = 2 }, out _);
        That(result.Accepted, "点券刚好时允许购物车单件续期");
        long purchased = result.Plan!.CashShopPayment!.PlannedAt.ToUnixTimeSeconds();
        var saved = InventoryService.Commit(repo, owner, role, result);
        var loaded = repo.LoadCharacter(owner, 0);
        That(saved.BlackDiamondExpiresAt == expiry + 2592000 && loaded.BlackDiamondExpiresAt == saved.BlackDiamondExpiresAt &&
            loaded.Fatigue == role.Fatigue && loaded.Inventory.Items.Single(i => i.Core.ItemId == 26154).ExpireTime == purchased + 2592000 &&
            loaded.Inventory.AccountWallet.Get(CurrencyKind.Cera) == 0 &&
            loaded.Inventory.AccountWallet.Get(CurrencyKind.TokenCera) == 3000 &&
            loaded.Inventory.AccountWallet.Get(CurrencyKind.HappyTokenCera) == 3000,
            "会员从原期限续期，称号从购买日起算，保留代币且不重复补疲劳");
    }

    public static async Task DiamondAsync(ServerOptions source, string root, TcpTestResources resources)
    {
        await using var f = new TcpTestFixture(source, Path.Combine(root, "diamond-shop"), resources: resources);
        var a = resources.ItemResources;
        DiamondRules(f, resources);
        var product = a.CashShop.Product(106954);
        if (product is null || !BlackDiamondOffer.Matches(product) || !a.CashShop.Mileage.CeraOnly.Contains(26154) ||
            !a.Items.TryGet(26154, out var template) || !BlackDiamondOffer.IsTitle(template))
        {
            Console.WriteLine("SKIP 黑钻商城 TCP 购买，当前资源未配置专用商品。已验证独立目录交易。");
            return;
        }
        var repo = new CharacterRepository(f.Database);
        var owners = new AccountOwners();
        using (var owner = owners.Acquire(f.Options.DevelopmentAccount, () => { }))
        {
            var first = repo.Create(owner, new("Diamond", resources.Towns.Room, resources.Towns.InitialReturn)
            {
                DungeonState = CharacterDungeonState.NewOrdinary, Level = 60, AcceptedStoryLevel = 1, Skills = resources.Characters.Get(0).Skills,
                Inventory = InventoryRewardGrantService.CreateStarter(resources.Characters.Get(0))
            });
            repo.Create(owner, new("DiaSibling", resources.Towns.Room, resources.Towns.InitialReturn)
            {
                DungeonState = CharacterDungeonState.NewOrdinary, Level = 60, AcceptedStoryLevel = 1, Skills = resources.Characters.Get(0).Skills,
                Inventory = InventoryRewardGrantService.CreateStarter(resources.Characters.Get(0))
            });
            foreach (var currency in new[] { CurrencyKind.TokenCera, CurrencyKind.HappyTokenCera, CurrencyKind.Cera })
                first = InventoryService.Commit(repo, owner, first,
                    new CurrencyService(a.GoldLimits).Grant(first, currency, currency == CurrencyKind.Cera ? 4000 : 2500));
        }
        await f.StartAsync();
        byte[] body = new byte[19];
        body[2] = 1;
        body[5] = 255;
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(7), 106954);
        string State() => f.Snapshot("SELECT * FROM account_wallets ORDER BY account") +
            f.Snapshot("SELECT * FROM account_currency_balances ORDER BY currency_kind") +
            f.Snapshot("SELECT * FROM character_fatigue ORDER BY character_id") +
            f.Snapshot("SELECT * FROM character_inventory_items ORDER BY item_uid");
        using (var peer = Open(f))
        {
            peer.Select();
            string before = State();
            f.Sql("CREATE TRIGGER fail_diamond BEFORE UPDATE ON character_fatigue WHEN NEW.maximum=188 BEGIN SELECT RAISE(ABORT,'diamond rollback'); END");
            peer.Send(64, body);
            peer.Closed();
            That(State() == before, "疲劳更新故障回滚点券、称号、黑钻、疲劳");
            f.Sql("DROP TRIGGER fail_diamond");
        }
        long start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using (var peer = Open(f))
        {
            peer.Select();
            var mile = MileageBefore(f, ExpectedCashMileage(product));
            peer.Send(64, body);
            var ack = peer.Expect(1, 64).Body;
            That(ack[0] == 1 && U32(ack, 6) == 106954, "黑钻商城购买成功");
            peer.Expect(0, 14);
            var balance = peer.Expect(0, 53).Body;
            That(U32(balance, 1) == 2000, "扣除2000普通点券");
            MileageAfter(peer, f, mile);
            That(U16(peer.Expect(0, 36).Body, 2) == 188, "疲劳上限立即更新");
            var premium = peer.Expect(0, 1760).Body;
            That(Enumerable.Range(0, premium[0]).Any(i => premium[1 + i * 9] == 56), "账号黑钻生效");
            That(peer.Expect(0, 66).Body[2] == 56, "黑钻横幅");
            peer.Expect(0, 2);
            peer.Expect(0, 2);
            string purchased = State();
            peer.Send(64, body);
            peer.Expect(1, 64, [0, 0, 0]);
            That(purchased == State(), "短时重复请求不再扣款");
        }
        using var lease = owners.Acquire(f.Options.DevelopmentAccount, () => { });
        var role = repo.LoadCharacter(lease, 0);
        var alt = repo.LoadCharacter(lease, 1);
        var title = role.Inventory.Items.Single(i => i.Core.ItemId == 26154);
        long earliest = start + BlackDiamondOffer.Seconds, latest = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + BlackDiamondOffer.Seconds;
        That(role.BlackDiamondExpiresAt >= earliest && role.BlackDiamondExpiresAt <= latest &&
            alt.BlackDiamondExpiresAt == role.BlackDiamondExpiresAt && alt.Inventory.Items.All(i => i.Core.ItemId != 26154) &&
            title.ExpireTime >= earliest && title.ExpireTime <= latest, "账号共享黑钻，称号仅在购买角色背包");
        That(role.Inventory.AccountWallet.Get(CurrencyKind.TokenCera) == 2500 &&
            role.Inventory.AccountWallet.Get(CurrencyKind.HappyTokenCera) == 2500 &&
            role.Inventory.AccountWallet.Get(CurrencyKind.Cera) == 2000, "代币不变，普通点券只扣一次");
    }
}
