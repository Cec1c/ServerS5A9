using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using DfoServer.Application;
using DfoServer.Development;
using DfoServer.Game.Accounts;
using DfoServer.Game.Auth;
using DfoServer.Game.Mailbox;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Items;
using DfoServer.Infrastructure;
using DfoServer.Network.Management;
using DfoServer.Persistence;
using DfoServer.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using static DfoServer.Testing.TestCheck;

namespace DfoServer;

internal static partial class AdminApiTests
{
    internal static async Task RunAsync()
    {
        int before = TestCheck.Count;
        Options();
        BanPersistence();
        LoadedQuestCatalog();
        await IdempotencyAsync();
        await HttpAsync(StorageProvider.Sqlite, null);
        await RegistrationTests.RunCoreAsync(autoRegister: false);
        if (Environment.GetEnvironmentVariable("S5A9_ADMIN_TEST_MARIADB") is { Length: > 0 } connection)
        {
            var parsed = new MySqlConnector.MySqlConnectionStringBuilder(connection);
            That(parsed.Database.StartsWith("s5a9_admin_test_", StringComparison.Ordinal), "MariaDB self-test requires a dedicated s5a9_admin_test_* database");
            await HttpAsync(StorageProvider.MariaDb, connection);
        }
        else Console.WriteLine("SKIP admin MariaDB integration: S5A9_ADMIN_TEST_MARIADB is not configured");
        Console.WriteLine($"PASS {TestCheck.Count - before} admin API / idempotency / auto-register assertions");
    }

    static void Options()
    {
        string? old = Environment.GetEnvironmentVariable("S5A9_AUTO_REGISTER");
        try
        {
            Environment.SetEnvironmentVariable("S5A9_AUTO_REGISTER", null);
            That(ServerOptions.Load().AutoRegister, "auto-registration defaults to On");
            Environment.SetEnvironmentVariable("S5A9_AUTO_REGISTER", "Off");
            That(!ServerOptions.Load().AutoRegister, "environment disables auto-registration");
            var command = ServerCommand.Parse(["--auto-register", "On", "--selftest-admin"]);
            That(command.Kind == ServerCommandKind.SelfTestAdmin && ServerOptions.Load(command.Options).AutoRegister, "CLI overrides environment");
            Environment.SetEnvironmentVariable("S5A9_AUTO_REGISTER", "invalid");
            Reject<InvalidDataException>(() => ServerOptions.Load(), "invalid environment fails closed");
            That(ServerOptions.Load(command.Options).AutoRegister, "explicit CLI overrides even invalid environment");
            Reject<InvalidDataException>(() => ServerOptions.Load(new Dictionary<string, string> { ["--auto-register"] = "false" }), "On/Off values are strict");
        }
        finally { Environment.SetEnvironmentVariable("S5A9_AUTO_REGISTER", old); }
    }

    static async Task HttpAsync(StorageProvider provider, string? connection)
    {
        using var backend = StorageBackendConfig.UseScope(provider, connection);
        string directory = Path.Combine(Path.GetTempPath(), "s5a9-admin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "game.db");
            var database = new SqliteGameDatabase(path);
            long Scalar(string sql)
            {
                using var db = database.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = sql;
                return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
            That(Scalar("SELECT COUNT(*) FROM accounts") == 0, "self-test refuses to reuse a nonempty database");
            var credentials = new AuthenticationRepository(path);
            var auth = new AuthenticationService(credentials, autoRegister: false);
            const string digest = "0123456789abcdef0123456789abcdef";
            foreach (string account in new[] { "alpha", "alpha_two", "beta" }) auth.Create(account, digest);
            auth.Disable("beta");
            That(auth.VerifyOrCreateLogin("closed_user", digest, IPAddress.Loopback, "test", TimeSpan.FromMinutes(1)).Failure == AuthenticationFailure.InvalidCredentials &&
                credentials.Find("closed_user") is null && Scalar("SELECT COUNT(*) FROM accounts") == 3, "Off rejects unknown game login without inserting a row");
            That(auth.VerifyOrCreateLogin("alpha", digest, IPAddress.Loopback, "test", TimeSpan.FromMinutes(1)).Succeeded, "Off preserves existing login");
            var telemetry = new GmTelemetryStore(path);
            void SeedCharacters()
            {
                using (var db = database.Open())
                using (var cmd = db.CreateCommand())
                {
                    cmd.CommandText = """
                        INSERT INTO characters(id,account,slot,name,town,area,x,y,direction) VALUES
                        (101,'alpha',0,'HeroOne',1,0,0,0,0),(102,'alpha',1,'HeroTwo',1,0,0,0,0),(103,'alpha_two',0,'Alt',1,0,0,0,0)
                        """;
                    cmd.ExecuteNonQuery();
                }
                telemetry.RecordLogin("alpha", "127.0.0.1", 1, true, "");
                telemetry.RecordLogin("alpha", "127.0.0.1", 1, true, "");
                telemetry.RecordLogin("beta", "127.0.0.1", 1, false, "disabled");
                using (var db = database.Open())
                using (var cmd = db.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO gm_login_history(account,client_ip,succeeded,created_at_utc) VALUES('alpha_two','127.0.0.1',1,$old)";
                    cmd.Parameters.AddWithValue("$old", DateTimeOffset.UtcNow.AddHours(-25).ToUnixTimeSeconds());
                    cmd.ExecuteNonQuery();
                    cmd.Parameters.Clear();
                    cmd.CommandText = "INSERT INTO gm_dungeon_clear_history(character_id,account,character_name,dungeon_id,cleared_at_utc) VALUES(101,'alpha','HeroOne',1,$now)";
                    cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    cmd.ExecuteNonQuery();
                }
            }
            int port;
            using (var listener = new TcpListener(IPAddress.Loopback, 0)) { listener.Start(); port = ((IPEndPoint)listener.LocalEndpoint).Port; }
            var options = new ServerOptions { GmWebPort = port, DataDirectory = directory, AutoRegister = false, StorageProvider = provider };
            var repository = new CharacterRepository(path);
            var owners = new AccountOwners();
            var limits = new GoldLimitCatalog("[gold limit from level]\n0 1000000 1 1000000\n[/gold limit from level]");
            var items = IdentityItems();
            var mailbox = new MailboxService(repository, items, limits, new EpicPieceCatalog("[piece list]\n999 998\n[/piece list]"));
            var data = new GmWebData(options, DateTimeOffset.UtcNow.AddMinutes(-1), new OnlineSessionDirectory(), new GmAccountDirectory(path),
                line => DevelopmentGm.Answer(line, "alpha", repository, owners, _ => null, mailbox, items), mailbox, limits, null, new GmAudit(Path.Combine(directory, "audit.jsonl")),
                banGuard: new RuntimeBanGuard(), accountManagement: new GmAccountManagement(credentials, owners), telemetry: telemetry, characterRepository: repository, accountOwners: owners);
            // Capture the selected backend before Kestrel starts its request execution contexts.
            _ = data.AdminAccounts(null, null, 1, 20);
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
            await using var app = builder.Build();
            GmWebServer.Map(app, data, port);
            await app.StartAsync();
            try
            {
                using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) };
                That(Scalar("SELECT COUNT(*) FROM characters") == 0, "quest HTTP test starts with no characters");
                await QuestsAsync(http);
                SeedCharacters();
                var meta = await http.GetFromJsonAsync<JsonElement>("/api/admin/v1/meta");
                That(meta.GetProperty("contractVersion").GetString() == "s5a9-admin-v1" && meta.GetProperty("gameLine").GetString() == "s5a9" &&
                    meta.GetProperty("maxLevel").GetInt32() == 95 && meta.GetProperty("storageProvider").GetString() == provider.ToString() &&
                    meta.GetProperty("partyRelayMode").GetString() == "InProcess" && !meta.GetProperty("autoRegister").GetBoolean() &&
                    meta.GetProperty("pvfChecksum").GetString() == "" && meta.GetProperty("capabilities").GetProperty("idempotency").GetBoolean() &&
                    !meta.GetProperty("capabilities").GetProperty("questCatalog").GetBoolean() &&
                    meta.GetProperty("capabilities").GetProperty("expectedCharacterId").GetBoolean() &&
                    meta.GetProperty("capabilities").GetProperty("banMutate").GetBoolean(), "meta exposes configured contract without PVF");
                var dashboard = await http.GetFromJsonAsync<JsonElement>("/api/admin/v1/dashboard");
                var activity = dashboard.GetProperty("recent24Hours");
                That(dashboard.GetProperty("totalAccounts").GetInt64() == 3 && dashboard.GetProperty("totalCharacters").GetInt64() == 3 &&
                    dashboard.GetProperty("disabledAccounts").GetInt64() == 1 && dashboard.GetProperty("online").GetInt32() == 0 &&
                    dashboard.GetProperty("uptimeSeconds").GetInt64() >= 60 && dashboard.GetProperty("observedAt").GetDateTimeOffset().Offset == TimeSpan.FromHours(8) &&
                    activity.GetProperty("successfulLogins").GetInt64() == 2 && activity.GetProperty("failedLogins").GetInt64() == 1 &&
                    activity.GetProperty("activeAccounts").GetInt64() == 1 && activity.GetProperty("dungeonClears").GetInt64() == 1 &&
                    activity.GetProperty("activeCharacters").GetInt64() == 1, "dashboard counts and 24-hour telemetry use real storage");
                await Page(http, "accounts?q=ALPHA&page=2&pageSize=1", 2, 1, "accountId", "alpha_two");
                await Page(http, "accounts?disabled=true", 1, 1, "accountId", "beta");
                await Page(http, "accounts?q=_", 1, 1, "accountId", "alpha_two");
                await Page(http, "accounts?q=%25", 0, 0);
                await Page(http, "accounts?q='OR%201=1--", 0, 0);
                await Page(http, "accounts?page=2147483647&pageSize=100", 3, 0);
                await Page(http, "characters?q=Hero&accountId=ALPHA&page=2&pageSize=1", 2, 1, "name", "HeroTwo");
                await Page(http, "characters?q=103", 1, 1, "name", "Alt");
                await Page(http, "characters?q=alpha_two", 1, 1, "accountId", "alpha_two");
                await Page(http, "characters?accountId=missing", 0, 0);
                foreach (string route in new[] { "accounts", "characters" })
                foreach (string query in new[] { "page=0", "page=-1", "pageSize=0", "pageSize=101", "page=abc", "page=2147483648", "q=%00", "q=" + new string('a', 161) })
                {
                    using var invalid = await http.GetAsync("/api/admin/v1/" + route + "?" + query);
                    That(invalid.StatusCode == HttpStatusCode.BadRequest, "invalid pagination/search rejected: " + query);
                }
                using var oldAccounts = await http.GetAsync("/api/accounts");
                That((await oldAccounts.Content.ReadFromJsonAsync<JsonElement>()).ValueKind == JsonValueKind.Array, "legacy account route remains an array");
                await MailAsync(http, database);
                await BansAsync(http);
                await IdentitiesAsync(http, database, repository, owners, mailbox);
                That(new AuthenticationService(credentials).VerifyOrCreateLogin("default_on", digest, IPAddress.Loopback, "test", TimeSpan.FromMinutes(1)).Succeeded &&
                    credentials.Find("default_on") is not null, "default authentication still creates unknown accounts");
            }
            finally { await app.StopAsync(); }
            Console.WriteLine("PASS admin HTTP / storage integration: " + provider);
        }
        finally { TestFiles.DeleteDirectory(directory, true); }
    }

    static async Task Page(HttpClient http, string route, long total, int count, string? field = null, string? value = null)
    {
        var page = await http.GetFromJsonAsync<JsonElement>("/api/admin/v1/" + route);
        var items = page.GetProperty("items");
        That(page.GetProperty("total").GetInt64() == total && items.GetArrayLength() == count &&
            page.GetProperty("page").GetInt32() >= 1 && page.GetProperty("pageSize").GetInt32() is >= 1 and <= 100 &&
            (field is null || items[0].GetProperty(field).GetString() == value), "paginated search: " + route);
    }

    static async Task MailAsync(HttpClient http, SqliteGameDatabase database)
    {
        async Task<HttpResponseMessage> Send(string? key, int gold = 100, bool header = true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/mail/gold")
            { Content = JsonContent.Create(new { account = "alpha", name = "HeroOne", gold, text = "admin self-test", confirm = true }) };
            if (header) request.Headers.Add("X-GM-Request", "1");
            if (key is not null) request.Headers.Add("Idempotency-Key", key);
            return await http.SendAsync(request);
        }
        using var first = await Send("mail-once");
        string body = await first.Content.ReadAsStringAsync();
        using var repeated = await Send("mail-once");
        That(first.IsSuccessStatusCode && repeated.StatusCode == first.StatusCode && await repeated.Content.ReadAsStringAsync() == body &&
            repeated.Headers.GetValues("X-Idempotency-Replayed").Single() == "true", "gold mail replays byte-identical JSON and status");
        using var changed = await Send("mail-once", 101);
        using var denied = await Send("mail-once", header: false);
        using var malformed = await Send(new string('k', 129));
        That(changed.StatusCode == HttpStatusCode.Conflict && denied.StatusCode == HttpStatusCode.Forbidden && malformed.StatusCode == HttpStatusCode.BadRequest,
            "body conflict, missing management header and oversized key cannot deliver mail");
        using (var db = database.Open())
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM mailbox_messages WHERE recipient_id=101";
            That(Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == 1, "only one actual persisted gold mail after retries");
        }
        using var legacy1 = await Send(null);
        using var legacy2 = await Send(null);
        That(legacy1.IsSuccessStatusCode && legacy2.IsSuccessStatusCode, "unkeyed management writes preserve old behavior");
        using var connection = database.Open();
        using var count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM mailbox_messages WHERE recipient_id=101";
        That(Convert.ToInt64(count.ExecuteScalar(), CultureInfo.InvariantCulture) == 3, "unkeyed mail requests each execute");
    }
}
