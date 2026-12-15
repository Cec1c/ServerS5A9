using DfoServer.Game.Dungeons;
using DfoServer.GameWorld.Dungeons;
using DfoServer.GameWorld.Towns;

namespace DfoServer.Game.Session;

internal sealed partial class GameSession
{
    // 每次选角从角色自己的正式成绩重建。换角色、断线重登均不沿用上一份快照。
    long permissionEpoch = -1;
    SortedDictionary<int, byte> dungeonPermissions = new();

    public IReadOnlyDictionary<int, byte> LoadDungeonPermissions(DungeonCatalog? catalog) => owner.Execute(() =>
    {
        var role = Selected ?? throw new InvalidOperationException("未选角");
        var clears = repository.ReadOrdinaryDifficultyClears(owner, role.Id);
        dungeonPermissions = OrdinaryDifficulty.Permissions(towns, catalog, WorldMapHoverDungeons.DungeonIds(towns), clears);
        permissionEpoch = SelectionEpoch;
        return dungeonPermissions;
    });

    // 权限来自本局已提交的成绩。公会里程等刷新会替换同一角色的资料，不会改变该成绩。
    // 只在 owner 内调用，生成和发送时都核对登录、选角和副本实例。
    bool IsCurrentPermissionClear(FormalDungeonReceipt receipt) =>
        Ready && permissionEpoch == SelectionEpoch && receipt.SelectionEpoch == SelectionEpoch &&
        receipt.Generation == owner.Generation && Selected?.Id == receipt.Character.Id &&
        formalDungeon?.Settlement is { Committed: true, Pending.PersistBestClearTime: true } &&
        formalDungeon.Run.Snapshot.Identity == receipt.Snapshot.Identity;

    public bool CanPublishDungeonPermissions(FormalDungeonReceipt receipt, IReadOnlyDictionary<int, byte> permissions)
        => owner.Execute(() => IsCurrentPermissionClear(receipt) && ReferenceEquals(dungeonPermissions, permissions));

    public IReadOnlyDictionary<int, byte>? AdvanceDungeonPermissions(DungeonCatalog catalog, FormalDungeonReceipt receipt)
        => owner.Execute<IReadOnlyDictionary<int, byte>?>(() =>
    {
        var entry = receipt.Entry;
        if (!IsCurrentPermissionClear(receipt) || entry.DungeonId > int.MaxValue) return null;
        int id = (int)entry.DungeonId;
        byte next = OrdinaryDifficulty.Next(towns, catalog, id, entry.Difficulty);
        if (next <= dungeonPermissions.GetValueOrDefault(id)) return null;
        // 写时复制，已进入发送队列的快照不受后续通关影响。
        dungeonPermissions = new(dungeonPermissions) { [id] = next };
        return dungeonPermissions;
    });
}
