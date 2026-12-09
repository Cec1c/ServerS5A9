using System.Runtime.CompilerServices;
using DfoServer.Game.Fame;
using DfoServer.Game.Characters;
using DfoServer.Game.Invite;
using DfoServer.Game.Woodpecker;
using DfoServer.Game.Session;
using DfoServer.GameWorld.Characters;
using DfoServer.Network.Builders;
using DfoServer.Network.Management;
using DfoServer.Network.Protocol;

namespace DfoServer.Network.Handlers;

internal sealed class FameHandler(Fame95Adapter adapter, FameProfessionNames names, OnlineSessionDirectory online,
    FameWebToken signer, Func<GameConnectionContext,string> baseUrl, TimeProvider clock, FameLeaderboard board, string? inviteUrl) : IGameCommandModule
{
    sealed class WebClick { internal readonly DateTimeOffset[] Last = new DateTimeOffset[3]; }
    readonly ConditionalWeakTable<GameConnectionContext, WebClick> clicks = new();
    public void Register(GameCommandRegistry commands)
    {
        commands.RegisterPrivate(FamePackets.WebOpcode, Web, nameof(FameHandler), UserStateRequirement.WorldReady);
    }

    internal async Task<CommandResult> Snapshot(GameConnectionContext ctx, Packet packet, ushort targetId)
    {
        if (ctx.Session.CaptureFame() is not { } viewer) return CommandResult.Handled;
        var source = ctx.Session;
        var target = viewer;
        if (targetId != viewer.Character.Id)
        {
            if (online.FindConnectionByCharacterId(targetId)?.Session is not { } peer ||
                peer.CaptureFame() is not { } peerView || peerView.Character.Id != targetId || peerView.Scene != viewer.Scene)
                return CommandResult.Handled;
            source = peer;
            target = peerView;
        }
        var body = FamePackets.Snapshot(packet.Body, target.Character);
        bool Current() => ctx.Session.StillViewing(viewer) && source.StillViewing(target);
        WriteScore(body, target.Character, clock.GetUtcNow(), Current);
        await ctx.Sender.Send(0, packet.Opcode, body, "lane1_fame_snapshot", Current);
        return CommandResult.Handled;
    }

    internal void WriteScore(byte[] body, Character c, DateTimeOffset now, Func<bool> current)
    {
        var score = adapter.Calculate(c, now);
        var profession = names.Get(c.Job,c.GrowType);
        FamePackets.WriteScore(body, score, profession);
        if (!current()) return;
        board.Upsert(new(c.Id,c.Name,c.Job,profession,c.Level,score.Total,score.Core,score.Other,score.RankIndex,
            score.RankName,FamePackets.Categories(score),now.ToUnixTimeSeconds()));
    }

    async Task<CommandResult> Web(GameConnectionContext ctx, Packet packet)
    {
        if (packet.Kind != 1) return CommandResult.Unhandled;
        int page = packet.Body.AsSpan() switch
        {
            var b when b.SequenceEqual("FMRK"u8) => 0,
            var b when b.SequenceEqual("INVT"u8) => 1,
            var b when b.SequenceEqual("WDPK"u8) => 2,
            _ => -1
        };
        if (page < 0) return CommandResult.Unhandled;
        if (page != 0 && string.IsNullOrEmpty(inviteUrl)) return CommandResult.Handled;
        if (ctx.Session.CaptureFame() is not { } viewer) return CommandResult.Handled;
        var now = clock.GetUtcNow();
        var click = clicks.GetOrCreateValue(ctx);
        if (now - click.Last[page] < TimeSpan.FromMilliseconds(300)) return CommandResult.Handled;
        string url;
        try
        {
            url = page switch
            {
                0 => baseUrl(ctx).TrimEnd('/') + "/fame-rank?t=" + signer.Issue(viewer.Account, viewer.Character.Id, viewer.Character.Name, now),
                1 => inviteUrl + "/invite?t=" + ctx.Session.IssueInviteMenuTicket(),
                _ => inviteUrl + "/woodpecker?t=" + ctx.Session.IssueWoodpeckerMenuTicket()
            };
        }
        catch (InviteError) { return CommandResult.Handled; }
        catch (WoodpeckerError) { return CommandResult.Handled; }
        click.Last[page] = now;
        await ctx.Sender.Send(1, packet.Opcode, FamePackets.Web(url), "lane1_fame_web", () => ctx.Session.StillViewing(viewer));
        return CommandResult.Handled;
    }
}
