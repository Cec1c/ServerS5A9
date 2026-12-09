using DfoServer.Game.Session;
using DfoServer.Game.Fame;
using DfoServer.Game.Woodpecker;
using DfoServer.GameWorld.Characters;
using DfoServer.Network.Management;
using DfoServer.Persistence;

namespace DfoServer.Infrastructure;

internal sealed record WoodpeckerRuntime(WoodpeckerService Service, WoodpeckerWebEndpoints Endpoints)
{
    internal static WoodpeckerRuntime Create(string databasePath, CharacterRepository repository,
        CharacterCatalog characters, OnlineSessionDirectory online, TimeProvider? clock, Fame95Adapter fame,
        string? fallbackGmToken = null)
    {
        string? key=Environment.GetEnvironmentVariable("DFO_WOODPECKER_GM_KEY");
        string reviewer=Environment.GetEnvironmentVariable("DFO_WOODPECKER_GM_NAME") ?? "gm";
        string Profession(byte job,byte grow)
        {
            var options=characters.Get(job).GrowthOptions;
            var branch=options.GrowTypes.FirstOrDefault(o=>o.Value==(grow&15));
            int awakening=grow>>4;
            if (branch!=null && awakening>0 && awakening<=branch.Awakenings.Count && branch.Awakenings[awakening-1].Length>0)
                return branch.Awakenings[awakening-1];
            return branch?.Label ?? options.BaseName;
        }
        var store=new WoodpeckerStore(databasePath,Profession,(db,tx,id) =>
            CharacterRepository.ReadFameRoster(db,tx,id,CancellationToken.None).SingleOrDefault() is { } c
                ? fame.Calculate(c,(clock ?? TimeProvider.System).GetUtcNow()).Total : null);
        var service=new WoodpeckerService(store,online,clock);
        var endpoints=new WoodpeckerWebEndpoints(service,reviewer,key,fallbackGmToken);
        repository.CollectWoodpeckerClears=true;
        return new(service,endpoints);
    }
}
