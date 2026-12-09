using DfoServer.Game.Characters;
using DfoServer.Game.Fame;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Characters;
using DfoServer.Network.Builders;
using DfoServer.Network.Handlers;
using DfoServer.Network.Management;
using DfoServer.Network.Protocol;
using DfoServer.Persistence;
using PvfLib;

namespace DfoServer.Infrastructure;

internal static class FameRuntime
{
    internal sealed record Registration(FameHandler Handler, FameHttpEndpoints Web, Fame95Adapter Calculator);

    public static Registration Create(ServerOptions options, ItemResources items, PvfArchive pvf, CharacterCatalog characters,
        CharacterRepository repository, OnlineSessionDirectory online, string playerWebBaseUrl, TimeProvider clock, ServerLog log)
    {
        string? secret = Environment.GetEnvironmentVariable("DFO_FAME_TOKEN_SECRET");
        var signer = new FameWebToken(secret);
        string? publicUrl = Environment.GetEnvironmentVariable("DFO_FAME_PUBLIC_URL")?.TrimEnd('/');
        string externalRules = Path.Combine(options.ResourcesDirectory, "Fame", "fame_rules.json");
        string rulesPath = Environment.GetEnvironmentVariable("DNFBRIDGE_FAME_RULES_PATH")
            ?? (File.Exists(externalRules) ? externalRules : Path.Combine(AppContext.BaseDirectory, "Resources", "Fame", "fame_rules.json"));
        FameRules rules;
        try { rules = FameRules.Load(rulesPath); }
        catch (Exception error) when (error is System.Text.Json.JsonException or IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            log.Write("fame_rules_fallback", new { Path = rulesPath, Reason = error.GetType().Name });
            rules = FameRules.Default;
        }
        int PartSet(string path) => EquipmentFile.ReadScript(pvf.ReadText,path).TryGetInt32("part set index",out int id) ? id : 0;
        var adapter = new Fame95Adapter(items.Items, items.CollectBoxes, PartSet, items.FameEquipment, items.FameStackable, rules);
        var professions = new FameProfessionNames(characters);
        FameRankRow[] Load(ushort? only, CancellationToken stop)
        {
            var now = clock.GetUtcNow();
            return repository.ReadFameRoster(only,stop).Select(c => {
                stop.ThrowIfCancellationRequested();
                var s = adapter.Calculate(c, now);
                return new FameRankRow(c.Id,c.Name,c.Job,professions.Get(c.Job,c.GrowType),c.Level,s.Total,s.Core,
                    s.Other,s.RankIndex,s.RankName,FamePackets.Categories(s),now.ToUnixTimeSeconds());
            }).ToArray();
        }
        var board = new FameLeaderboard(ct => Load(null,ct), (id,ct) => Load(id,ct).SingleOrDefault(),
            rules.RankNames.ToArray(), rules.RankThresholds.ToArray());
        var web = new FameHttpEndpoints(board, signer, clock, options.ResourcesDirectory);
        var handler = new FameHandler(adapter, professions, online, signer,
            _ => publicUrl ?? playerWebBaseUrl, clock, board, playerWebBaseUrl);
        return new(handler, web, adapter);
    }
}
