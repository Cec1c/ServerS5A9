using System.Data.Common;
using Microsoft.Data.Sqlite;
using MySqlConnector;

namespace DfoServer.Persistence;

internal sealed class SqliteGameDatabase
{
    readonly bool isMariaDb;
    readonly string connectionString;
    // 仅核心自测缩短命令忙等。0 表示无限等待，不能用来制造可观察的 SQLITE_BUSY。用完必须改回 null。
    internal static int? TestCommandTimeoutSeconds;

    public SqliteGameDatabase(string path)
    {
        if (StorageBackendConfig.IsMariaDb)
        {
            isMariaDb = true;
            string rawCs = StorageBackendConfig.MariaDbConnectionString
                ?? throw new InvalidDataException("MariaDB 模式缺少连接串配置");
            connectionString = MariaDbDatabaseBootstrap.Initialize(rawCs, StorageBackendConfig.SchemaCheck);
        }
        else
        {
            isMariaDb = false;
            connectionString = SqliteDatabaseBootstrap.Initialize(path);
        }
    }

    internal bool IsMariaDb => isMariaDb;

    public DbConnection Open() => Open(TestCommandTimeoutSeconds ?? 30, immediate: false);

    // 引导候战专用。SQLite 下 busy_timeout 固定 0；MariaDB 下独立设置 innodb_lock_wait_timeout=1 快速返回。
    internal ImmediateConnection OpenImmediate() => isMariaDb
        ? new ImmediateConnection(Open(1, immediate: true), 0, isMariaDb: true)
        : new ImmediateConnection(Open(0, immediate: true), (TestCommandTimeoutSeconds ?? 30) * 1000, isMariaDb: false);

    DbConnection Open(int timeoutSeconds, bool immediate)
    {
        if (isMariaDb)
        {
            string cs = timeoutSeconds == 30
                ? connectionString
                : MariaDbDatabaseBootstrap.NormalizeConnectionString(connectionString, Math.Max(1, timeoutSeconds));
            var raw = new MySqlConnection(cs);
            try
            {
                raw.Open();
                MariaDbDatabaseBootstrap.ConfigureSession(raw);
                if (immediate)
                {
                    using var cmd = raw.CreateCommand();
                    cmd.CommandText = "SET SESSION innodb_lock_wait_timeout=1";
                    cmd.ExecuteNonQuery();
                }
                return new MariaDbCompatConnection(raw);
            }
            catch
            {
                raw.Dispose();
                throw;
            }
        }

        var db = new SqliteConnection(connectionString);
        try
        {
            db.Open();
            if (immediate)
            {
                // 0 在 CommandTimeout 里表示无限等待，所以这里不经过命令，直接改 sqlite 忙等。
                SQLitePCL.raw.sqlite3_busy_timeout(db.Handle, 0);
                return db;
            }
            db.DefaultTimeout = timeoutSeconds;
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA busy_timeout=" + timeoutSeconds * 1000 + ";PRAGMA synchronous=NORMAL;PRAGMA foreign_keys=ON;PRAGMA ignore_check_constraints=0";
            command.ExecuteNonQuery();
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }
}

internal sealed class ImmediateConnection(DbConnection connection, int restoreBusyMilliseconds, bool isMariaDb = false) : IDisposable
{
    internal DbConnection Connection => connection;
    bool disposed;
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            if (isMariaDb && connection is MariaDbCompatConnection maria)
            {
                using var cmd = maria.Inner.CreateCommand();
                cmd.CommandText = "SET SESSION innodb_lock_wait_timeout=DEFAULT";
                cmd.ExecuteNonQuery();
            }
            else if (connection is SqliteConnection sqlite)
            {
                SQLitePCL.raw.sqlite3_busy_timeout(sqlite.Handle, restoreBusyMilliseconds);
            }
        }
        catch (Exception) { }
        finally { connection.Dispose(); }
    }
}
