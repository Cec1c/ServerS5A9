using DfoServer.Persistence;

namespace DfoServer.Infrastructure;

internal sealed partial class GmWebData
{
    readonly Lazy<GmAdminQueries> adminQueries = new(() => new(Path.Combine(options.DataDirectory, "game.db")));

    public object AdminMeta() => new
    {
        contractVersion = "s5a9-admin-v1", gameLine = "s5a9", maxLevel = 95,
        storageProvider = options.StorageProvider.ToString(), partyRelayMode = options.PartyRelayMode.ToString(),
        autoRegister = options.AutoRegister, pvfChecksum,
        capabilities = new
        {
            dashboard = true, accounts = true, characters = true, mail = true, inventory = true,
            progression = true, contracts = telemetry is not null && characterRepository is not null && accountOwners is not null,
            quotas = telemetry is not null, broadcast = noticeSender is not null, catalog = items is not null, idempotency = true,
            banMutate = banGuard is not null, expectedCharacterId = true, questCatalog = questCatalog?.HasQuestCatalog == true
        }
    };

    public object AdminDashboard()
    {
        var now = DateTimeOffset.UtcNow;
        var counts = adminQueries.Value.Counts(now);
        return new
        {
            observedAt = now.ToOffset(TimeSpan.FromHours(8)), startedAt,
            uptimeSeconds = Math.Max(0, (long)(now - startedAt).TotalSeconds), online = Online().Length,
            totalAccounts = counts.Accounts, totalCharacters = counts.Characters, disabledAccounts = counts.DisabledAccounts,
            runtimeBannedAccounts = banGuard?.Current.Accounts.Values.Count(ban => !ban.ExpiresAtUtc.HasValue || ban.ExpiresAtUtc.Value > now.ToUnixTimeSeconds()) ?? 0,
            storageProvider = options.StorageProvider.ToString(),
            partyRelay = new
            {
                enabled = options.PartyRelayEnabled, mode = options.PartyRelayMode.ToString(),
                initialized = partyRelay is not null, boundPorts = partyRelay?.BoundPorts ?? 0,
                poolSize = options.PartyRelayPoolSize
            },
            recent24Hours = counts.Recent24Hours
        };
    }

    public object AdminAccounts(string? query, bool? disabled, int page, int pageSize) => adminQueries.Value.Accounts(query, disabled, page, pageSize);
    public object AdminCharacters(string? query, string? accountId, int page, int pageSize) => adminQueries.Value.Characters(query, accountId, page, pageSize);

    public object AdminQuests(string? query, string? category, int page, int pageSize) => questCatalog?.GlobalQuests(query, category, page, pageSize)
        ?? new { items = Array.Empty<object>(), total = 0, page, pageSize, catalogAvailable = false };
}
