using System.Collections.Immutable;
using DfoServer.Game.Inventory.Models;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Items;

namespace DfoServer.Game.Invite;

internal sealed class InviteService(IInviteStore store, InviteToken tokens, Func<int,ItemTemplate> resolve,
    OnlineSessionDirectory online, TimeProvider? clock = null, Action<string>? diagnostic = null)
{
    readonly TimeProvider time = clock ?? TimeProvider.System;

    public string IssueForMenu(GameSession session) =>
        session.WithInviteSelection(null, actor =>
        {
            if (!ReferenceEquals(online.Find(actor.Account),session)) throw InviteError.Unauthorized();
            store.GetInviteStatus(actor);
            return tokens.Sign(actor, time.GetUtcNow());
        });

    public string IssueForLogin(Game.Auth.AuthenticatedIdentity identity)
    {
        var session = online.Find(identity.AccountId) ?? throw InviteError.Unauthorized();
        return session.WithInviteSelection(null, actor => actor.CredentialRevision == identity.AuthGeneration ?
            tokens.Sign(actor, time.GetUtcNow()) : throw InviteError.Unauthorized());
    }

    public InviteStatus Status(string? token) => Use(token, store.GetInviteStatus);
    public InviteStatus Bind(string? token, string? code) =>
        Use(token, actor => store.BindInvite(actor, InviteRules.NormalizeCode(code), time.GetUtcNow()));
    public InviteStatus Claim(string? token)
    {
        var before = Status(token);
        if (before.Claimed) throw InviteError.Claimed();
        if (!before.CanClaim) throw InviteError.Ineligible();
        var now = time.GetUtcNow();
        ImmutableArray<InventoryItem> rewards;
        try { rewards = InviteRewards.ItemIds(before).Select(id => InviteRewards.PrepareItem(id, resolve, now)).ToImmutableArray(); }
        catch (Exception e) when (e is InvalidDataException or KeyNotFoundException or FileNotFoundException or ArgumentOutOfRangeException)
        {
            diagnostic?.Invoke("reward_catalog_unavailable");
            throw new InviteError(503, "奖励道具配置暂不可用，请稍后重试。");
        }
        var actor = tokens.Verify(token, time.GetUtcNow());
        var session = online.Find(actor.Account) ?? throw InviteError.Unauthorized();
        var view = session.WithInviteSelection(actor, current => store.ClaimInvite(current, rewards, now));
        try { session.NotifyMailbox(actor.Character); }
        catch (Exception) { diagnostic?.Invoke("mail_notification_failed"); }
        return view;
    }

    InviteStatus Use(string? token, Func<InviteActor,InviteStatus> action)
    {
        var actor = tokens.Verify(token, time.GetUtcNow());
        var session = online.Find(actor.Account) ?? throw InviteError.Unauthorized();
        return session.WithInviteSelection(actor, action);
    }
}
