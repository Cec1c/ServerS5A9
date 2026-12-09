using DfoServer.Game.Chat;
using DfoServer.Game.Session;
using DfoServer.Network;
using DfoServer.Network.Builders;

namespace DfoServer.Development;

/// <summary>
/// GM <c>notice</c> / 广播出口：支持弹窗公告（<c>NOTI 0x06AD</c>）、聊天栏系统消息（<c>NOTI 502</c>）及官方 GM 喇叭（<c>NOTI 0x0076</c>）。
/// </summary>
internal sealed class GmNoticeSender(OnlineSessionDirectory online)
{
    /// <summary>GM 公告标题，固定「系统公告」。</summary>
    public const string Title = "系统公告";

    internal ChatProbeConnection? FindScoreTarget(string name) => online.FindConnectionByCharacterName(name);

    /// <summary>发送泵与 GM 审计里使用的动作名。</summary>
    public const string Action = "gm_notice";

    /// <summary>全服广播，返回实际入队的连接数（不含未就绪/未选角连接）。</summary>
    public int Broadcast(string body, out bool truncated) => BroadcastPopup(Title, body, null, out truncated);

    /// <summary>自定义标题或定向角色的弹窗公告。</summary>
    public int BroadcastPopup(string title, string body, string? targetCharacter, out bool truncated)
    {
        string heading = string.IsNullOrWhiteSpace(title) ? Title : title.Trim();
        byte[] frame = ServerNoticePackets.Build(heading, body, out truncated);
        if (!string.IsNullOrWhiteSpace(targetCharacter))
        {
            var target = online.FindConnectionByCharacterName(targetCharacter);
            if (target is null || !target.Session.Ready || target.Session.Selected is null)
                return 0;
            target.Probe((ushort)NotiPacketType.AAS_TIPS, frame, Action);
            return 1;
        }
        return online.ProbeAll((ushort)NotiPacketType.AAS_TIPS, frame, Action);
    }

    /// <summary>聊天栏系统消息（NOTI 502）。</summary>
    public int BroadcastSystemChat(string text, string? targetCharacter = null)
    {
        byte[] frame = ServerNoticePackets.Message(ServerNoticeDisplay.Chat, text);
        if (!string.IsNullOrWhiteSpace(targetCharacter))
        {
            var target = online.FindConnectionByCharacterName(targetCharacter);
            if (target is null || !target.Session.Ready || target.Session.Selected is null)
                return 0;
            target.Probe((ushort)NotiPacketType.SERVER_NOTICE_MESSAGE, frame, "gm_system_chat");
            return 1;
        }
        return online.ProbeAll((ushort)NotiPacketType.SERVER_NOTICE_MESSAGE, frame, "gm_system_chat");
    }

    /// <summary>官方 GM 全服喇叭（NOTI 0x0076 OfficialMegaphone）。</summary>
    public int BroadcastMegaphone(string speaker, string text)
    {
        string name = string.IsNullOrWhiteSpace(speaker) ? "GM公告" : speaker.Trim();
        byte[] frame = MegaphonePackets.Build(ChatKind.OfficialMegaphone, name, text);
        return online.ProbeAll((ushort)NotiPacketType.MEGAPHONE_MSG, frame, "gm_megaphone");
    }

    /// <summary>只投给指定角色当前所在连接；角色不在线（或已回到选角）返回 <c>false</c>。</summary>
    public bool Send(string characterName, string body, out bool truncated) =>
        BroadcastPopup(Title, body, characterName, out truncated) > 0;
}
