using System.Collections.Immutable;
using System.Security.Cryptography;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Inventory.Services;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Invite;

internal sealed class InviteError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
    public static InviteError Unauthorized() => new(401, "登录凭证无效或已过期，请重新打开邀请页面。");
    public static InviteError Claimed() => new(409, "本账号已领取过邀请奖励，每个账号终身限领一次。");
    public static InviteError Ineligible() => new(400, "尚未达成领奖条件，需完成指定95地下城或团队卢克二阶段。");
}

internal sealed record InviteActor(string Account, ushort Character, long CredentialRevision, Guid Session, long Epoch);
internal sealed record InviteStatus(string AccountId, string Account, string CharacterName, string RegisteredAt,
    bool IsNewPlayer, string MyCode, string BoundInviterCode, string BoundInviterName, bool SelfLukeCleared, bool SelfQualified,
    int InvitedCount, int InvitedClearedCount, int Progress, int ProgressTarget, bool CanClaim,
    bool Claimed, string ClaimedRole, string ClaimedAt);

internal static class InviteRules
{
    public static readonly long Cutoff = new DateTimeOffset(2026,11,26,0,0,0,TimeSpan.FromHours(8)).ToUnixTimeSeconds();
    const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    public static bool IsNew(long? signup) => signup >= Cutoff;
    public static bool QualifiesAdvanced(Game.Dungeons.DungeonEntryPlan entry) =>
        entry.RequiresFatigueOwner && !entry.IsQuestReplay && entry.DungeonId switch
        {
            530 or 8523 or 291100320 or 291100322 => true,
            7191 => entry.IsCosmo && entry.Difficulty == 4,
            _ => false
        };
    public static string NewCode() => "ARAD-" + RandomNumberGenerator.GetString(Alphabet, 6);
    public static string NormalizeCode(string? value)
    {
        string code = (value ?? "").Trim().Replace(" ", "").ToUpperInvariant();
        if (code.Length == 10 && code.StartsWith("ARAD", StringComparison.Ordinal)) code = code.Insert(4,"-");
        if (code.Length != 11 || !code.StartsWith("ARAD-", StringComparison.Ordinal) ||
            code.AsSpan(5).ContainsAnyExcept(Alphabet))
            throw new InviteError(400, "邀请码格式不正确，请输入 ARAD-XXXXXX。");
        return code;
    }
}

internal sealed record InviteRaidSettlement(Guid SettlementId, int RaidListId, int FinalDungeon, int Phase, bool Team,
    bool Successful, bool Refunded, int Retries, int ParticipantClears, int MinimumClears)
{
    // Phase 使用面向玩家的阶段号；由团本的终局事务传入已冻结的参与记录。
    public bool Qualifies => SettlementId != Guid.Empty && RaidListId == 1 && FinalDungeon == 5062 && Phase == 2 &&
        Team && Successful && !Refunded && Retries == 0 && ParticipantClears >= Math.Max(2, MinimumClears);
}

internal static class InviteRewards
{
    static readonly ImmutableArray<int> NewPlayer = [490006075, 490008570, 490702979];
    static readonly ImmutableArray<int> Inviter = [490006075, 2681594, 490702979];
    public static bool AsNewPlayer(InviteStatus view) => view.BoundInviterCode.Length != 0 && view.SelfQualified;
    public static ImmutableArray<int> ItemIds(InviteStatus view) => AsNewPlayer(view) ? NewPlayer : Inviter;
    public static int Count(int id) => id switch
    {
        490006075 => 4, // 95 每盒一万欢乐代币，两种身份均发四万。
        2681594 => 2,
        _ => 1
    };
    public static InventoryItem PrepareItem(int id, Func<int, ItemTemplate> resolve, DateTimeOffset now)
    {
        ItemTemplate template = resolve(id);
        if (template.Id != id || template.Kind != ItemKind.Consumable || template.IsPremiumService ||
            template.AcquisitionContract is not null || !template.Expiration.SupportsCreation)
            throw new InvalidDataException("邀请奖励必须为可创建的消耗品实体。");
        var core = InventoryRewardGrantService.Create(template, Count(id), now);
        if (core.IsExpired(now.ToUnixTimeSeconds())) throw new InvalidDataException("邀请奖励已过期。");
        return InventoryRewardGrantService.CreateItem(template,
            new(ItemSlotBoundService.List(template.Kind), ItemSlotBoundService.Range(template.Kind,(ushort)0).Start), core);
    }
}

internal interface IInviteStore
{
    InviteStatus GetInviteStatus(InviteActor actor);
    InviteStatus BindInvite(InviteActor actor, string normalizedCode, DateTimeOffset now);
    InviteStatus ClaimInvite(InviteActor actor, ImmutableArray<InventoryItem> rewards, DateTimeOffset now);
}
