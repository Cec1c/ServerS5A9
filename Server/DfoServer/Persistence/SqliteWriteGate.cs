using System.Data;
using System.Data.Common;
using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace DfoServer.Persistence;

/// <summary>
/// SQLite 进程内单写者闸门（写入准入）；当后端切换为 MariaDB (InnoDB) 时自动绕过全局单写锁，
/// 直接按连接池行级锁并发执行写事务，彻底消除全服写排队瓶颈。
/// </summary>
internal static class SqliteWriteGate
{
    static readonly SemaphoreSlim Gate = new(1, 1);

    [ThreadStatic] static int depth;

    static int active;
    static int peak;

    internal static int ActiveWriters => Volatile.Read(ref active);
    internal static int PeakWriters => Volatile.Read(ref peak);
    internal static bool HeldByCurrentThread => depth > 0;

    internal static void ResetPeak() => Volatile.Write(ref peak, Volatile.Read(ref active));

    internal static SqliteWriteLease Enter(DbConnection db, string action, bool deferred, string? sql)
    {
        if (db is MariaDbCompatConnection maria)
        {
            // MariaDB InnoDB 行级锁并发：不取进程全局单写闸门，使用 READ COMMITTED 减少 Gap Lock 死锁。
            long mariaEntered = Stopwatch.GetTimestamp();
            try
            {
                var tx = maria.BeginTransaction(IsolationLevel.ReadCommitted);
                return new SqliteWriteLease(tx, action, sql, acquired: false, mariaEntered, trackedInGate: false);
            }
            catch
            {
                SqliteDbDiagnostics.Report("begin_transaction", action, ElapsedMilliseconds(mariaEntered), sql);
                throw;
            }
        }

        var sqlite = (SqliteConnection)db;
        long requested = Stopwatch.GetTimestamp();
        bool acquired = false;
        if (depth == 0)
        {
            Gate.Wait();
            acquired = true;
            depth = 1;
            int running = Interlocked.Increment(ref active);
            int high = Volatile.Read(ref peak);
            while (running > high && Interlocked.CompareExchange(ref peak, running, high) != high)
                high = Volatile.Read(ref peak);
            SqliteDbDiagnostics.Report("gate_wait", action, ElapsedMilliseconds(requested), sql);
        }
        else
        {
            depth++;
        }

        long entered = Stopwatch.GetTimestamp();
        try
        {
            return new SqliteWriteLease(sqlite.BeginTransaction(deferred: deferred), action, sql, acquired, entered, trackedInGate: true);
        }
        catch
        {
            SqliteDbDiagnostics.Report("begin_transaction", action, ElapsedMilliseconds(entered), sql);
            Release(acquired);
            throw;
        }
    }

    internal static bool TryTake(string action, out IDisposable? held)
    {
        if (StorageBackendConfig.IsMariaDb)
        {
            held = NoopHold.Instance;
            return true;
        }
        held = null;
        if (depth != 0 || !Gate.Wait(0)) return false;
        depth = 1;
        int running = Interlocked.Increment(ref active);
        int high = Volatile.Read(ref peak);
        while (running > high && Interlocked.CompareExchange(ref peak, running, high) != high)
            high = Volatile.Read(ref peak);
        SqliteDbDiagnostics.Report("gate_wait", action, 0, null);
        held = new GateHold();
        return true;
    }

    sealed class NoopHold : IDisposable
    {
        internal static readonly NoopHold Instance = new();
        public void Dispose() { }
    }

    sealed class GateHold : IDisposable
    {
        bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Release(true);
        }
    }

    internal static void Release(bool acquired)
    {
        if (acquired)
        {
            depth = 0;
            Interlocked.Decrement(ref active);
            Gate.Release();
            return;
        }
        depth = Math.Max(0, depth - 1);
    }

    internal static long ElapsedMilliseconds(long started) => (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}

internal sealed class SqliteWriteLease : IDisposable
{
    readonly string action;
    readonly string? sql;
    readonly bool acquired;
    readonly bool trackedInGate;
    readonly long entered;
    bool disposed;

    internal SqliteWriteLease(DbTransaction transaction, string action, string? sql, bool acquired, long entered, bool trackedInGate = true)
    {
        Transaction = transaction;
        this.action = action;
        this.sql = sql;
        this.acquired = acquired;
        this.entered = entered;
        this.trackedInGate = trackedInGate;
    }

    internal DbTransaction Transaction { get; }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            SqliteDbDiagnostics.Report("write_transaction", action, SqliteWriteGate.ElapsedMilliseconds(entered), sql);
        }
        finally
        {
            if (trackedInGate) SqliteWriteGate.Release(acquired);
        }
    }
}

internal static class SqliteTransactions
{
    internal static SqliteWriteLease BeginWrite(this DbConnection db, string action, bool deferred = false, string? sql = null)
        => SqliteWriteGate.Enter(db, action, deferred, sql);

    internal static DbTransaction BeginRead(this DbConnection db) => db switch
    {
        SqliteConnection sqlite => sqlite.BeginTransaction(deferred: true),
        _ => db.BeginTransaction(IsolationLevel.ReadCommitted)
    };
}
