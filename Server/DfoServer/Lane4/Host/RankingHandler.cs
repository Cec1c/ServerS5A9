using System.Runtime.CompilerServices;
using DfoServer.Game.Session;
using DfoServer.Network.Protocol;
using DfoServer.Game.Ranking;

namespace DfoServer.Network.Handlers;

// 生命周期由连接持有。主线程只校验包和分配有界工作名额，写包沿用该连接原有的发送泵。
internal sealed class RankingHandler(Func<string, RankRequest, DateTimeOffset, CancellationToken, byte[]> read, TimeProvider clock, SemaphoreSlim workers,
    Action<Exception> report) : IGameCommandModule
{
    sealed class SessionQuery
    {
        internal long? Last;
        internal int Busy;
        internal long Sequence;
    }

    readonly ConditionalWeakTable<GameConnectionContext,SessionQuery> states = new();

    public void Register(GameCommandRegistry commands) =>
        commands.RegisterPrivate(AccountRanking.Opcode, Handle, nameof(RankingHandler), UserStateRequirement.CharacterSelected);

    Task<CommandResult> Handle(GameConnectionContext context, Packet packet)
    {
        if (!AccountRanking.TryParse(packet.Body, out var query) || context.Session.Selected is not { } character)
            return Task.FromResult(CommandResult.Handled);
        var state = states.GetValue(context, _ => new());
        long now = clock.GetTimestamp();
        if (state.Last is long last && clock.GetElapsedTime(last, now) < TimeSpan.FromSeconds(1))
            return Task.FromResult(CommandResult.Handled);
        state.Last = now;
        long sequence = Interlocked.Increment(ref state.Sequence);
        long epoch = context.Session.SelectionEpoch;
        bool Current() => !context.Stop.IsCancellationRequested && context.Owner.IsCurrent &&
            context.Session.SelectionEpoch == epoch && context.Session.Selected?.Id == character.Id &&
            sequence == Volatile.Read(ref state.Sequence);

        void Post(byte[] body)
        {
            if (Current())
                context.Sender.TryPostXiaoyue(AccountRanking.Opcode, body, Current);
        }

        if (Interlocked.CompareExchange(ref state.Busy, 1, 0) != 0)
            Post(AccountRanking.Failure(query, 2));
        else if (!workers.Wait(0))
        {
            Volatile.Write(ref state.Busy, 0);
            Post(AccountRanking.Failure(query, 2));
        }
        else
        {
            DateTimeOffset at = clock.GetUtcNow();
            _ = Task.Run(() =>
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.Stop);
                    timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    if (Current()) Post(read(context.Owner.Account, query, at, timeout.Token));
                }
                catch (Exception error)
                {
                    report(error);
                    Post(AccountRanking.Failure(query, 4));
                }
                finally
                {
                    workers.Release();
                    Volatile.Write(ref state.Busy, 0);
                }
            });
        }
        return Task.FromResult(CommandResult.Handled);
    }
}
