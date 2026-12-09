namespace DfoServer.Persistence;

// 统一数据库瞬态锁/死锁重试：
// - SQLite: SQLITE_BUSY=5 / SQLITE_LOCKED=6
// - MariaDB: Deadlock=1213 / LockWaitTimeout=1205
// 约束冲突、损坏等其它异常仍按原语义向上抛出。
internal static class SqliteBusyRetry
{
    internal static readonly int[] DelaysMilliseconds = [25, 50, 100, 200];

    public static int MaxAttempts => DelaysMilliseconds.Length + 1;

    public static bool IsBusy(Exception error) => DbErrors.IsTransientRetryable(error);

    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> work, CancellationToken stop)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await work();
            }
            catch (Exception error) when (IsBusy(error) && attempt < MaxAttempts)
            {
                int delay = DelaysMilliseconds[attempt - 1];
                await Task.Delay(delay + Random.Shared.Next(delay / 2 + 1), stop);
            }
        }
    }

    public static async Task<(bool Completed, T Value)> TryExecuteAsync<T>(Func<Task<T>> work, CancellationToken stop,
        Action<Exception, int>? exhausted = null)
    {
        try
        {
            return (true, await ExecuteAsync(work, stop));
        }
        catch (Exception error) when (IsBusy(error))
        {
            exhausted?.Invoke(error, MaxAttempts);
            return (false, default!);
        }
    }
}
