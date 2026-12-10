using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DfoServer.Development;
using DfoServer.Game.Accounts;
using DfoServer.Game.Auth;
using DfoServer.Game.Characters;
using DfoServer.Game.Currency;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.Game.Mailbox;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Items;
using DfoServer.GameWorld.Quests;
using DfoServer.Persistence;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static partial class AdminApiTests
{
    static async Task<HttpResponseMessage> AdminPost(HttpClient http, string route, object body, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-GM-Request", "1");
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        return await http.SendAsync(request);
    }

    static async Task BansAsync(HttpClient http)
    {
        async Task<JsonElement> Snapshot() => (await http.GetFromJsonAsync<JsonElement>("/api/security/bans")).GetProperty("data");
        var initial = await Snapshot();
        That(initial.GetProperty("revision").GetInt64() == 0, "ban revision starts at zero");
        using var unconfirmed = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "account", target = "denied", action = "ban" });
        using var invalidIp = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "ip", target = "127.0.0.1", action = "ban", confirm = true });
        That(unconfirmed.StatusCode == HttpStatusCode.BadRequest && invalidIp.StatusCode == HttpStatusCode.BadRequest &&
            (await Snapshot()).GetProperty("revision").GetInt64() == 0, "confirmation and target validation precede mutation");
        // Both clients observe the same snapshot; unconditional single-target mutations merge in the guard lock.
        var responses = await Task.WhenAll(new[] { "ban_alpha", "ban_beta" }.Select(target => AdminPost(http,
            "/api/admin/v1/security/bans/mutate", new { kind = "account", target, confirm = true, action = "ban" }, target)));
        foreach (var response in responses) { using (response) That(response.IsSuccessStatusCode, "concurrent independent ban succeeds"); }
        var both = await Snapshot();
        That(both.GetProperty("revision").GetInt64() == 2 && both.GetProperty("accounts").GetArrayLength() == 2,
            "concurrent mutations retain both targets with two revisions");
        using var replay = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "account", target = "ban_alpha", confirm = true, action = "ban" }, "ban_alpha");
        That(replay.IsSuccessStatusCode && replay.Headers.GetValues("X-Idempotency-Replayed").Single() == "true" &&
            (await Snapshot()).GetProperty("revision").GetInt64() == 2, "mutate uses management idempotency guard");
        using var syncConflict = await AdminPost(http, "/api/security/bans/sync", new { accounts = Array.Empty<object>(), confirm = true, expectedRevision = 0 });
        using var mutateConflict = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "account", target = "ban_alpha", confirm = true, action = "unban", expectedRevision = 0 });
        foreach (var response in new[] { syncConflict, mutateConflict })
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            That(response.StatusCode == HttpStatusCode.Conflict && body.GetProperty("code").GetString() == "ban_revision_conflict" &&
                body.GetProperty("currentRevision").GetInt64() == 2, "stale sync/mutate reject with current revision");
        }
        using var ip = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "ip", target = "192.0.2.1", confirm = true, action = "ban" });
        using var cidr = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "cidr", target = "198.51.100.7/24", confirm = true, action = "ban" });
        That(ip.IsSuccessStatusCode && cidr.IsSuccessStatusCode, "IP and CIDR mutate succeed");
        using var casSync = await AdminPost(http, "/api/security/bans/sync", new { accounts = new[] { new { target = "ban_gamma", reason = "test" } }, confirm = true, preserveOmitted = true, expectedRevision = 4 });
        var kept = await Snapshot();
        That(casSync.IsSuccessStatusCode && kept.GetProperty("revision").GetInt64() == 5 && kept.GetProperty("accounts").GetArrayLength() == 1 &&
            kept.GetProperty("ips").GetArrayLength() == 1 && kept.GetProperty("cidrs")[0].GetProperty("target").GetString() == "198.51.100.0/24",
            "CAS sync preserves omitted categories and normalizes CIDR identity");
        var competing = await Task.WhenAll(new[] { "cas_alpha", "cas_beta" }.Select(target => AdminPost(http, "/api/admin/v1/security/bans/mutate",
            new { kind = "account", target, confirm = true, action = "ban", expectedRevision = 5 })));
        That(competing.Count(r => r.IsSuccessStatusCode) == 1 && competing.Count(r => r.StatusCode == HttpStatusCode.Conflict) == 1,
            "same-revision CAS admits exactly one concurrent writer");
        foreach (var response in competing) response.Dispose();
        using var remove = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "cidr", target = "198.51.100.99/24", confirm = true, action = "unban" });
        That(remove.IsSuccessStatusCode && (await Snapshot()).GetProperty("cidrs").GetArrayLength() == 0, "equivalent CIDR unban removes only that network");
        using var unrelatedRemove = await AdminPost(http, "/api/admin/v1/security/bans/mutate", new { kind = "account", target = "ban_gamma", action = "unban", confirm = true });
        var remaining = await Snapshot();
        That(unrelatedRemove.IsSuccessStatusCode && remaining.GetProperty("accounts").GetArrayLength() == 1 && remaining.GetProperty("ips").GetArrayLength() == 1,
            "unbanning one account preserves concurrent writer and other categories");
        using var legacy = await AdminPost(http, "/api/security/bans/sync", new { confirm = true });
        var empty = await Snapshot();
        That(legacy.IsSuccessStatusCode && empty.GetProperty("accounts").GetArrayLength() == 0 && empty.GetProperty("ips").GetArrayLength() == 0,
            "unversioned legacy sync still replaces all categories");
    }

    static void BanPersistence()
    {
        string path = Path.Combine(Path.GetTempPath(), "admin-bans-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var guard = new RuntimeBanGuard(path);
            var change = new RuntimeBanMutation("account", " MixedCase ", "ban", "test", null, null);
            That(guard.Mutate(change).Snapshot.Revision == 1 && !guard.Mutate(change).Changed && guard.Current.Revision == 2,
                "accepted identical writes advance revision without changing rules");
            var loaded = new RuntimeBanGuard(path);
            That(loaded.Current.Revision == 2 && loaded.IsAccountBlocked("mixedcase", out _), "persisted revision and rules reload together");
            That(loaded.Mutate(change with { Action = "unban", ExpectedRevision = 2 }).Snapshot.Revision == 3, "revision continues after restart");
            File.WriteAllText(path, "{\"accounts\":[{\"target\":\"legacy\",\"reason\":\"\"}]}");
            var old = new RuntimeBanGuard(path);
            That(old.Current.Revision == 1 && old.IsAccountBlocked("legacy", out _), "nonempty legacy ban files start at revision one");
            File.WriteAllText(path, "{}");
            That(new RuntimeBanGuard(path).Current.Revision == 0, "empty legacy ban files start at revision zero");
        }
        finally { File.Delete(path); }
    }

    static async Task QuestsAsync(HttpClient http)
    {
        var page = await http.GetFromJsonAsync<JsonElement>("/api/admin/v1/quests");
        That(page.GetProperty("items").GetArrayLength() == 0 && page.GetProperty("total").GetInt32() == 0 &&
            page.GetProperty("page").GetInt32() == 1 && page.GetProperty("pageSize").GetInt32() == 50 &&
            !page.GetProperty("catalogAvailable").GetBoolean(), "quest HTTP works without any character or PVF");
        foreach (string query in new[] { "page=0", "pageSize=0", "pageSize=101", "page=bad", "category=unknown", "q=%00", "q=" + new string('a', 161) })
        {
            using var response = await http.GetAsync("/api/admin/v1/quests?" + query);
            That(response.StatusCode == HttpStatusCode.BadRequest, "quest pagination/search validation: " + query);
        }
    }

    static void LoadedQuestCatalog()
    {
        StoryQuest Quest(int id, string name) => new(id, "synthetic/" + id, "", 0, [], 0, 0, 1, 95, [], null, null, null, [], null, null, [])
        { Definition = new([new("name", [new(5, 0, name)], [])]) };
        var catalog = new DevelopmentCatalog(null!, null!, new QuestCatalog(new Dictionary<int, StoryQuest>
        { [10] = Quest(10, "Alpha Quest"), [20] = Quest(20, "Alpha Other"), [30] = Quest(30, "") }));
        var page = JsonSerializer.SerializeToElement(catalog.GlobalQuests("ALPHA", null, 2, 1));
        That(page.GetProperty("catalogAvailable").GetBoolean() && page.GetProperty("total").GetInt32() == 2 &&
            page.GetProperty("items")[0].GetProperty("id").GetInt32() == 20, "loaded global quest names paginate without a role");
        var last = JsonSerializer.SerializeToElement(catalog.GlobalQuests(null, "*", int.MaxValue, 100));
        That(last.GetProperty("total").GetInt32() == 3 && last.GetProperty("items").GetArrayLength() == 0, "quest offset cannot overflow");
        var unnamed = JsonSerializer.SerializeToElement(catalog.GlobalQuests("30", null, 1, 50));
        That(unnamed.GetProperty("items")[0].GetProperty("name").GetString() == "任务 30", "missing loaded name has deterministic fallback");
        var filtered = JsonSerializer.SerializeToElement(catalog.GlobalQuests(null, "main", 1, 50));
        That(filtered.GetProperty("total").GetInt32() == 0, "global catalog uses existing grade/category mapping");
    }

    static ItemCatalog IdentityItems()
    {
        var items = new ItemCatalog(null!, new Dictionary<int, string>(), new Dictionary<int, string>(), 0);
        items.PrefillTemplates(new Dictionary<int, ItemTemplate>
        { [90001] = new(90001, ItemKind.Equipment, 12, 1, 10, 1, 0, 0, 1, "", ushort.MaxValue, 0, "Admin Test") });
        return items;
    }

    static async Task IdentitiesAsync(HttpClient http, SqliteGameDatabase database, CharacterRepository repository, AccountOwners owners, MailboxService mailbox)
    {
        void Execute(string sql) { using var db = database.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
        long Scalar(string sql) { using var db = database.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = sql; return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture); }
        string Assets() => string.Join("/", new[] { "SELECT COUNT(*) FROM mailbox_messages", "SELECT COUNT(*) FROM mailbox_attachments",
            "SELECT COUNT(*) FROM character_inventory_items", "SELECT COALESCE(SUM(gold),0) FROM characters", "SELECT COALESCE(SUM(gold),0) FROM mailbox_messages" }.Select(Scalar));
        const string insert = "INSERT INTO characters(id,account,slot,name,town,area,x,y,direction) VALUES ";
        Execute(insert + "(201,'alpha',2,'Frozen',1,0,0,0,0),(202,'alpha',3,'OtherFrozen',1,0,0,0,0)");
        async Task CheckAll(string scenario)
        {
            string before = Assets();
            foreach (string route in new[] { "/api/mail/item", "/api/mail/set", "/api/mail/gold", "/api/direct/item", "/api/direct/set" })
            {
                using var response = await AdminPost(http, route, new { account = "alpha", name = "Frozen", itemId = 90001, count = 1,
                    upgrade = 0, refine = 0, setIndex = 5, members = new[] { 90001, 90002 }, gold = 10, confirm = true, returnFirst = true, expectedCharacterId = 201 });
                var result = await response.Content.ReadFromJsonAsync<JsonElement>();
                That(response.StatusCode == HttpStatusCode.Conflict && result.GetProperty("code").GetString() == "character_identity_mismatch",
                    scenario + " returns identity conflict at " + route);
            }
            That(Assets() == before, scenario + " leaves mail, attachments, inventory and gold untouched");
        }
        var preview = await http.GetFromJsonAsync<JsonElement>("/api/admin/v1/characters?accountId=alpha&q=201");
        That(preview.GetProperty("items")[0].GetProperty("id").GetInt32() == 201, "HTTP preview freezes the original character ID");
        var frozen = mailbox.FindRecipient("Frozen")!;
        foreach (string route in new[] { "/api/mail/item", "/api/mail/set", "/api/mail/gold", "/api/direct/item", "/api/direct/set" })
        foreach (long invalidId in new[] { 0L, -1L, 2147483648L })
        {
            using var invalid = await AdminPost(http, route, new { account = "alpha", name = "Frozen", itemId = 90001, count = 1,
                setIndex = 5, members = new[] { 90001, 90002 }, gold = 10, confirm = true, expectedCharacterId = invalidId });
            That(invalid.StatusCode == HttpStatusCode.BadRequest, "positive int32 expected ID required: " + route);
        }
        Execute("UPDATE characters SET name='RenamedFrozen' WHERE id=201");
        await CheckAll("rename after preview");
        long created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var item = InventoryRewardGrantService.CreateItem(IdentityItems().Get(90001), new(InventoryListType.Main, 9),
            InventoryRewardGrantService.Create(IdentityItems().Get(90001)));
        var stale = new MailboxDelivery("admin-stale", frozen, "GM", "test", 10, [item], created, created + 86400) { ExpectedCharacterId = 201 };
        string unchanged = Assets();
        That(mailbox.Deliver(stale).Error == MailboxError.CharacterIdMismatch && Assets() == unchanged,
            "transaction rechecks identity after recipient resolution with zero assets");
        Execute("UPDATE characters SET name='Frozen' WHERE id=202");
        await CheckAll("same-account name replacement");
        Execute("DELETE FROM characters WHERE id=201");
        Execute("UPDATE characters SET name='OtherFrozen' WHERE id=202");
        Execute(insert + "(203,'alpha',2,'Frozen',1,0,0,0,0)");
        await CheckAll("delete and recreate after preview");
        var correct = mailbox.FindRecipient("Frozen")!;
        var delivery = stale with { Key = "admin-batch-good", Recipient = correct, ExpectedCharacterId = 203 };
        var batch = mailbox.DeliverBatch([delivery, delivery with { Key = "admin-batch-bad", ExpectedCharacterId = 201 }]);
        That(batch.Error == MailboxError.CharacterIdMismatch && Assets() == unchanged, "second-chunk mismatch rolls back first chunk and held item");
        using var success = await AdminPost(http, "/api/mail/gold", new { account = "alpha", name = "Frozen", gold = 10, confirm = true, expectedCharacterId = 203 }, "frozen-success");
        var receipt = await success.Content.ReadFromJsonAsync<JsonElement>();
        That(success.IsSuccessStatusCode && receipt.GetProperty("data").GetProperty("characterId").GetInt32() == 203,
            "matching identity succeeds and reports actual recipient ID");
        var delivered = mailbox.DeliverBatch([delivery, delivery with { Key = "admin-batch-second" }]);
        That(delivered.Error == MailboxError.None && delivered.MailIds.Length == 2, "matching identity atomically delivers both real item/gold mails");
        using var owner = owners.Acquire("alpha", () => { });
        var session = new GameSession(repository, null!, owner);
        int plans = 0;
        try
        {
            session.CommitDevelopmentInventory("Frozen", true, character => { plans++; return CurrencyService.SetGold(character, 77); }, "failed", 201);
            That(false, "mismatched direct owner must throw");
        }
        catch (InvalidDataException error) { That(error.Message == ExpectedCharacter.Mismatch && plans == 0, "owner rejects ID before planning assets"); }
        var updated = session.CommitDevelopmentInventory("Frozen", true, character => CurrencyService.SetGold(character, 77), "failed", 203);
        That(updated.Id == 203 && repository.LoadCharacter(owner, 2).Inventory.Gold == 77, "matching owner ID commits via existing inventory service");
    }
}
