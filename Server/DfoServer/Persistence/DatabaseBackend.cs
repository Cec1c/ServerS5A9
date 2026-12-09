using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using MySqlConnector;

namespace DfoServer.Persistence;

// 持久化存储后端全局配置与测试作用域覆盖：
// - 默认 StorageProvider = Sqlite（保持所有单测与离线工具 100% 兼容）；
// - 正式服或 MariaDB 专项回归通过 Configure/UseScope 切换至 MariaDb。
internal static class StorageBackendConfig
{
    static volatile StorageProvider globalProvider = StorageProvider.Sqlite;
    static volatile string? globalMariaDbConnectionString;
    static volatile MariaDbSchemaCheckMode globalSchemaCheck = MariaDbSchemaCheckMode.AutoInit;

    static readonly AsyncLocal<BackendOverride?> Scoped = new();

    internal static StorageProvider Provider => Scoped.Value?.Provider ?? globalProvider;
    internal static string? MariaDbConnectionString => Scoped.Value?.ConnectionString ?? globalMariaDbConnectionString;
    internal static MariaDbSchemaCheckMode SchemaCheck => Scoped.Value?.SchemaCheck ?? globalSchemaCheck;
    internal static bool IsMariaDb => Provider == StorageProvider.MariaDb;

    internal static void Configure(ServerOptions options)
    {
        globalProvider = options.StorageProvider;
        globalMariaDbConnectionString = options.MariaDbConnectionString;
        globalSchemaCheck = options.MariaDbSchemaCheck;
    }

    internal static IDisposable UseScope(StorageProvider provider, string? mariaDbConnectionString = null,
        MariaDbSchemaCheckMode schemaCheck = MariaDbSchemaCheckMode.AutoInit)
    {
        var previous = Scoped.Value;
        Scoped.Value = new BackendOverride(provider, mariaDbConnectionString, schemaCheck);
        return new ScopeLease(previous);
    }

    sealed record BackendOverride(StorageProvider Provider, string? ConnectionString, MariaDbSchemaCheckMode SchemaCheck);

    sealed class ScopeLease(BackendOverride? previous) : IDisposable
    {
        bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Scoped.Value = previous;
        }
    }
}

// 统一数据库异常分类（屏蔽 SQLite / MariaDB 驱动差异）：
// - SQLite: BUSY=5 / LOCKED=6；CONSTRAINT=19；UNIQUE=2067/1555
// - MariaDB: Deadlock=1213 / LockWaitTimeout=1205；DuplicateKey=1062；FK/Check/Signal=1451,1452,4025,1644
internal static class DbErrors
{
    internal static bool IsTransientRetryable(Exception error) => error switch
    {
        SqliteException sqlite => sqlite.SqliteErrorCode is 5 or 6,
        MySqlException mysql => mysql.Number is 1213 or 1205,
        _ => false
    };

    internal static bool IsUniqueViolation(Exception error) => error switch
    {
        SqliteException sqlite => sqlite.SqliteExtendedErrorCode is 2067 or 1555 ||
            (sqlite.SqliteErrorCode == 19 && sqlite.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)),
        MySqlException mysql => mysql.Number == 1062,
        _ => false
    };

    internal static bool IsConstraintViolation(Exception error) => error switch
    {
        SqliteException sqlite => sqlite.SqliteErrorCode == 19,
        MySqlException mysql => mysql.Number is 1062 or 1451 or 1452 or 4025 or 1644 or 1048,
        _ => false
    };

    internal static bool IsDatabaseException(Exception error) =>
        error is DbException or SqliteException or MySqlException;

    internal static (int? PrimaryCode, int? ExtendedCode) Codes(Exception error) => error switch
    {
        SqliteException sqlite => (sqlite.SqliteErrorCode, sqlite.SqliteExtendedErrorCode),
        MySqlException mysql => (mysql.Number, (int)mysql.ErrorCode),
        _ => (null, null)
    };
}

// 统一 ADO.NET 参数与连接辅助扩展（保持全库 AddWithValue("$name", value) 零侵入写法）
internal static class DbCommandCompatExtensions
{
    internal static DbParameter AddWithValue(this DbParameterCollection parameters, string parameterName, object? value)
    {
        if (parameters is SqliteParameterCollection sqliteParams)
            return sqliteParams.AddWithValue(parameterName, value ?? DBNull.Value);

        string normalized = parameterName.StartsWith('$') ? "@" + parameterName[1..] : parameterName;
        var param = new MySqlParameter(normalized, value ?? DBNull.Value);
        parameters.Add(param);
        return param;
    }

    internal static DbParameter AddTyped(this DbParameterCollection parameters, string parameterName, DbType dbType)
    {
        if (parameters is SqliteParameterCollection sqliteParams)
        {
            var sqliteType = dbType switch
            {
                DbType.String or DbType.AnsiString => SqliteType.Text,
                DbType.Binary => SqliteType.Blob,
                DbType.Double or DbType.Single => SqliteType.Real,
                _ => SqliteType.Integer
            };
            return sqliteParams.Add(parameterName, sqliteType);
        }
        string normalized = parameterName.StartsWith('$') ? "@" + parameterName[1..] : parameterName;
        var param = new MySqlParameter { ParameterName = normalized, DbType = dbType };
        parameters.Add(param);
        return param;
    }

    internal static bool IsMariaDb(this DbConnection connection) => connection is MariaDbCompatConnection;

    // 仅在 MariaDB InnoDB 行级锁模式下为高竞争读改写查询追加 FOR UPDATE，SQLite 返回空串。
    internal static string ForUpdate(this DbConnection connection) =>
        connection is MariaDbCompatConnection ? " FOR UPDATE" : "";

    // 统一连接取消注册：SQLite 使用 sqlite3_interrupt，MariaDB 使用 DbCommand.Cancel。
    internal static IDisposable RegisterInterrupt(this DbConnection connection, CancellationToken token, DbCommand? command = null)
    {
        if (connection is SqliteConnection sqlite)
            return token.Register(() => SQLitePCL.raw.sqlite3_interrupt(sqlite.Handle));
        if (command is not null)
            return token.Register(() => { try { command.Cancel(); } catch { } });
        return EmptyDisposable.Instance;
    }

    sealed class EmptyDisposable : IDisposable
    {
        internal static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
