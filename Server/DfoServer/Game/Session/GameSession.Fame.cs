using DfoServer.Game.Chat;
using DfoServer.Game.Characters;

namespace DfoServer.Game.Session;

internal sealed record FameView(Character Character, string Account, long Epoch, ChatScene Scene);

internal sealed partial class GameSession
{
    internal FameView? CaptureFame()
    {
        try
        {
            return owner.Execute(() => Ready && Selected is { } c
                ? new FameView(c, owner.Account, SelectionEpoch, ChatSceneOf(c)) : null);
        }
        catch (InvalidOperationException) when (!owner.IsCurrent) { return null; }
    }

    // 可作发送泵守卫，禁止在持有查看者锁时再获取目标账号锁。
    internal bool StillViewing(FameView captured) => owner.IsCurrent && Ready &&
        SelectionEpoch == captured.Epoch && ReferenceEquals(Selected, captured.Character);
}
