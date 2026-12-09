using DfoServer.Game.Invite;

namespace DfoServer.Game.Session;

internal sealed partial class GameSession
{
    readonly Guid inviteSessionId = Guid.NewGuid();
    internal Func<GameSession,string>? InviteMenuIssuer { private get; set; }
    internal string IssueInviteMenuTicket() => InviteMenuIssuer?.Invoke(this) ?? throw InviteError.Unauthorized();
    internal T WithInviteSelection<T>(InviteActor? expected, Func<InviteActor,T> action)
    {
        try
        {
            return owner.Execute(() =>
            {
                if (!Ready || Selected is not { } character || Identity?.AccountId != owner.Account)
                    throw InviteError.Unauthorized();
                var current = new InviteActor(owner.Account, character.Id, Identity.AuthGeneration, inviteSessionId, SelectionEpoch);
                if (expected is not null && expected != current) throw InviteError.Unauthorized();
                return action(current);
            });
        }
        catch (InvalidOperationException) when (!owner.IsCurrent) { throw InviteError.Unauthorized(); }
    }
}
