using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using MySqlConnector;

namespace DfoServer.Persistence;

// 轻量级 MariaDB ADO.NET 兼容包装：
// - 持有池化 MySqlConnection，零全局写锁，InnoDB READ COMMITTED 行级锁并发；
// - MariaDbCompatCommand 自动执行词法级 SQL 翻译、$param -> @param 映射、
//   ON CONFLICT TryInsert->(catch 1062) Update/Ignore、以及 SUM()/LAST_INSERT_ID() 返回值 long 对齐。
internal sealed class MariaDbCompatConnection(MySqlConnection inner) : DbConnection
{
    internal MySqlConnection Inner => inner;

    [AllowNull]
    public override string ConnectionString
    {
        get => inner.ConnectionString;
        set => inner.ConnectionString = value;
    }

    public override string Database => inner.Database;
    public override string DataSource => inner.DataSource;
    public override string ServerVersion => inner.ServerVersion;
    public override ConnectionState State => inner.State;

    public override void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);
    public override void Close() => inner.Close();
    public override void Open() => inner.Open();
    public override Task OpenAsync(CancellationToken cancellationToken) => inner.OpenAsync(cancellationToken);

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        new MariaDbCompatTransaction(this, inner.BeginTransaction(isolationLevel));

    protected override DbCommand CreateDbCommand() => new MariaDbCompatCommand(this);

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => inner.DisposeAsync();
}

internal sealed class MariaDbCompatTransaction(MariaDbCompatConnection connection, MySqlTransaction inner) : DbTransaction
{
    internal MySqlTransaction Inner => inner;
    public override IsolationLevel IsolationLevel => inner.IsolationLevel;
    protected override DbConnection DbConnection => connection;

    public override void Commit() => inner.Commit();
    public override Task CommitAsync(CancellationToken cancellationToken = default) => inner.CommitAsync(cancellationToken);
    public override void Rollback() => inner.Rollback();
    public override Task RollbackAsync(CancellationToken cancellationToken = default) => inner.RollbackAsync(cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => inner.DisposeAsync();
}

internal sealed class MariaDbCompatCommand : DbCommand
{
    readonly MariaDbCompatConnection connection;
    readonly MySqlCommand inner;
    readonly MariaDbCompatParameterCollection parameters;
    string commandText = "";
    MariaDbCompatTransaction? transaction;

    internal MariaDbCompatCommand(MariaDbCompatConnection connection)
    {
        this.connection = connection;
        inner = connection.Inner.CreateCommand();
        parameters = new MariaDbCompatParameterCollection(inner.Parameters);
    }

    [AllowNull]
    public override string CommandText
    {
        get => commandText;
        set => commandText = value ?? "";
    }

    public override int CommandTimeout
    {
        get => inner.CommandTimeout;
        set => inner.CommandTimeout = value;
    }

    public override CommandType CommandType
    {
        get => inner.CommandType;
        set => inner.CommandType = value;
    }

    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource
    {
        get => inner.UpdatedRowSource;
        set => inner.UpdatedRowSource = value;
    }

    protected override DbConnection? DbConnection
    {
        get => connection;
        set { }
    }

    protected override DbParameterCollection DbParameterCollection => parameters;

    protected override DbTransaction? DbTransaction
    {
        get => transaction;
        set
        {
            transaction = value as MariaDbCompatTransaction;
            inner.Transaction = transaction?.Inner;
        }
    }

    public override void Cancel() => inner.Cancel();
    public override void Prepare() => inner.Prepare();
    protected override DbParameter CreateDbParameter() => new MySqlParameter();

    public override int ExecuteNonQuery()
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        switch (plan.Kind)
        {
            case TranslatedExecutionKind.TryInsertIgnoreDuplicate:
                inner.CommandText = plan.PrimarySql;
                try { return inner.ExecuteNonQuery(); }
                catch (MySqlException ex) when (ex.Number == 1062) { return 0; }

            case TranslatedExecutionKind.TryInsertThenUpdate:
                inner.CommandText = plan.PrimarySql;
                try { return inner.ExecuteNonQuery(); }
                catch (MySqlException ex) when (ex.Number == 1062)
                {
                    inner.CommandText = plan.FallbackUpdateSql!;
                    return inner.ExecuteNonQuery();
                }

            case TranslatedExecutionKind.InsertOnDuplicateNormalizeAffected:
                inner.CommandText = plan.PrimarySql;
                int affected = inner.ExecuteNonQuery();
                return affected == 2 ? 1 : affected;

            default:
                inner.CommandText = plan.PrimarySql;
                return inner.ExecuteNonQuery();
        }
    }

    public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        switch (plan.Kind)
        {
            case TranslatedExecutionKind.TryInsertIgnoreDuplicate:
                inner.CommandText = plan.PrimarySql;
                try { return await inner.ExecuteNonQueryAsync(cancellationToken); }
                catch (MySqlException ex) when (ex.Number == 1062) { return 0; }

            case TranslatedExecutionKind.TryInsertThenUpdate:
                inner.CommandText = plan.PrimarySql;
                try { return await inner.ExecuteNonQueryAsync(cancellationToken); }
                catch (MySqlException ex) when (ex.Number == 1062)
                {
                    inner.CommandText = plan.FallbackUpdateSql!;
                    return await inner.ExecuteNonQueryAsync(cancellationToken);
                }

            case TranslatedExecutionKind.InsertOnDuplicateNormalizeAffected:
                inner.CommandText = plan.PrimarySql;
                int affected = await inner.ExecuteNonQueryAsync(cancellationToken);
                return affected == 2 ? 1 : affected;

            default:
                inner.CommandText = plan.PrimarySql;
                return await inner.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public override object? ExecuteScalar()
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        inner.CommandText = plan.PrimarySql;
        return NormalizeScalar(inner.ExecuteScalar());
    }

    public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        inner.CommandText = plan.PrimarySql;
        return NormalizeScalar(await inner.ExecuteScalarAsync(cancellationToken));
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        inner.CommandText = plan.PrimarySql;
        using var raw = inner.ExecuteReader(behavior);
        return MariaDbCompatDataReader.Materialize(raw);
    }

    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
    {
        var plan = MariaDbSqlTranslator.Translate(commandText);
        inner.CommandText = plan.PrimarySql;
        await using var raw = await inner.ExecuteReaderAsync(behavior, cancellationToken);
        return await MariaDbCompatDataReader.MaterializeAsync(raw, cancellationToken);
    }

    static object? NormalizeScalar(object? value) => value switch
    {
        null or DBNull => null,
        long l => l,
        int i => (long)i,
        short s => (long)s,
        sbyte sb => (long)sb,
        byte b => (long)b,
        uint ui => (long)ui,
        ulong ul => checked((long)ul),
        decimal d when d == decimal.Truncate(d) && d >= long.MinValue && d <= long.MaxValue => (long)d,
        DateTime dt => dt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"),
        _ => value
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class MariaDbCompatParameterCollection(MySqlParameterCollection inner) : DbParameterCollection
{
    static string NormalizeName(string name) =>
        name.StartsWith('$') ? "@" + name[1..] : name;

    public override int Count => inner.Count;
    public override object SyncRoot => ((ICollection)inner).SyncRoot;

    public override int Add(object value)
    {
        if (value is MySqlParameter mp)
        {
            mp.ParameterName = NormalizeName(mp.ParameterName);
            return ((IList)inner).Add(mp);
        }
        if (value is DbParameter dp)
        {
            var converted = new MySqlParameter(NormalizeName(dp.ParameterName), dp.Value ?? DBNull.Value)
            {
                DbType = dp.DbType
            };
            return ((IList)inner).Add(converted);
        }
        return ((IList)inner).Add(value);
    }

    public override void AddRange(Array values)
    {
        foreach (object value in values) Add(value);
    }

    public override void Clear() => inner.Clear();
    public override bool Contains(object value) => inner.Contains(value);
    public override bool Contains(string value) => inner.Contains(NormalizeName(value));
    public override void CopyTo(Array array, int index) => inner.CopyTo(array, index);
    public override IEnumerator GetEnumerator() => inner.GetEnumerator();
    public override int IndexOf(object value) => inner.IndexOf(value);
    public override int IndexOf(string parameterName) => inner.IndexOf(NormalizeName(parameterName));

    public override void Insert(int index, object value)
    {
        if (value is MySqlParameter mp) mp.ParameterName = NormalizeName(mp.ParameterName);
        inner.Insert(index, value);
    }

    public override void Remove(object value) => inner.Remove(value);
    public override void RemoveAt(int index) => inner.RemoveAt(index);
    public override void RemoveAt(string parameterName) => inner.RemoveAt(NormalizeName(parameterName));
    protected override DbParameter GetParameter(int index) => inner[index];
    protected override DbParameter GetParameter(string parameterName) => inner[NormalizeName(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => inner[index] = (MySqlParameter)value;
    protected override void SetParameter(string parameterName, DbParameter value) => inner[NormalizeName(parameterName)] = (MySqlParameter)value;
}

// 内存缓冲式 DataReader：在 ExecuteReader 时立即消费完毕并关闭底层 MySqlDataReader，
// 使同一连接/同一 Command 上可自由嵌套多个 DataReader 或边读边写，与 SQLite 行为 100% 等价。
internal sealed class MariaDbCompatDataReader : DbDataReader
{
    sealed record ResultSet(string[] Names, Type[] FieldTypes, string[] TypeNames, List<object[]> Rows, Dictionary<string, int> NameIndex);

    readonly List<ResultSet> results;
    readonly int recordsAffected;
    int resultIndex;
    int rowIndex = -1;
    bool closed;

    MariaDbCompatDataReader(List<ResultSet> results, int recordsAffected)
    {
        this.results = results;
        this.recordsAffected = recordsAffected;
    }

    internal static MariaDbCompatDataReader Materialize(MySqlDataReader reader)
    {
        var sets = new List<ResultSet>(1);
        do
        {
            int cols = reader.FieldCount;
            var names = new string[cols];
            var types = new Type[cols];
            var typeNames = new string[cols];
            var map = new Dictionary<string, int>(cols, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cols; i++)
            {
                names[i] = reader.GetName(i);
                types[i] = reader.GetFieldType(i);
                typeNames[i] = reader.GetDataTypeName(i);
                map.TryAdd(names[i], i);
            }
            var rows = new List<object[]>();
            while (reader.Read())
            {
                var row = new object[cols];
                reader.GetValues(row);
                rows.Add(row);
            }
            sets.Add(new ResultSet(names, types, typeNames, rows, map));
        } while (reader.NextResult());
        return new MariaDbCompatDataReader(sets, reader.RecordsAffected);
    }

    internal static async Task<MariaDbCompatDataReader> MaterializeAsync(MySqlDataReader reader, CancellationToken ct)
    {
        var sets = new List<ResultSet>(1);
        do
        {
            int cols = reader.FieldCount;
            var names = new string[cols];
            var types = new Type[cols];
            var typeNames = new string[cols];
            var map = new Dictionary<string, int>(cols, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cols; i++)
            {
                names[i] = reader.GetName(i);
                types[i] = reader.GetFieldType(i);
                typeNames[i] = reader.GetDataTypeName(i);
                map.TryAdd(names[i], i);
            }
            var rows = new List<object[]>();
            while (await reader.ReadAsync(ct))
            {
                var row = new object[cols];
                reader.GetValues(row);
                rows.Add(row);
            }
            sets.Add(new ResultSet(names, types, typeNames, rows, map));
        } while (await reader.NextResultAsync(ct));
        return new MariaDbCompatDataReader(sets, reader.RecordsAffected);
    }

    ResultSet CurrentSet => results[resultIndex];
    object[] CurrentRow => CurrentSet.Rows[rowIndex];

    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(GetOrdinal(name));
    public override int Depth => 0;
    public override int FieldCount => CurrentSet.Names.Length;
    public override bool HasRows => CurrentSet.Rows.Count > 0;
    public override bool IsClosed => closed;
    public override int RecordsAffected => recordsAffected;

    public override bool GetBoolean(int ordinal) => Convert.ToInt64(CurrentRow[ordinal]) != 0;
    public override byte GetByte(int ordinal) => Convert.ToByte(CurrentRow[ordinal]);
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
    {
        byte[] bytes = CurrentRow[ordinal] as byte[] ?? [];
        if (buffer is null) return bytes.Length;
        if (dataOffset >= bytes.Length) return 0;
        int count = (int)Math.Min(length, bytes.Length - dataOffset);
        Buffer.BlockCopy(bytes, (int)dataOffset, buffer, bufferOffset, count);
        return count;
    }
    public override char GetChar(int ordinal) => Convert.ToChar(CurrentRow[ordinal]);
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        string text = GetString(ordinal);
        if (buffer is null) return text.Length;
        if (dataOffset >= text.Length) return 0;
        int count = (int)Math.Min(length, text.Length - dataOffset);
        text.CopyTo((int)dataOffset, buffer, bufferOffset, count);
        return count;
    }
    public override string GetDataTypeName(int ordinal) => CurrentSet.TypeNames[ordinal];
    public override DateTime GetDateTime(int ordinal) => Convert.ToDateTime(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override decimal GetDecimal(int ordinal) => Convert.ToDecimal(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override double GetDouble(int ordinal) => Convert.ToDouble(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override Type GetFieldType(int ordinal) => CurrentSet.FieldTypes[ordinal];
    public override float GetFloat(int ordinal) => Convert.ToSingle(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override Guid GetGuid(int ordinal) => CurrentRow[ordinal] is Guid g ? g : Guid.Parse(GetString(ordinal));
    public override short GetInt16(int ordinal) => Convert.ToInt16(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override int GetInt32(int ordinal) => Convert.ToInt32(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override long GetInt64(int ordinal) => Convert.ToInt64(CurrentRow[ordinal], System.Globalization.CultureInfo.InvariantCulture);
    public override string GetName(int ordinal) => CurrentSet.Names[ordinal];
    public override int GetOrdinal(string name) => CurrentSet.NameIndex.TryGetValue(name, out int idx)
        ? idx : throw new IndexOutOfRangeException("Column not found: " + name);
    public override string GetString(int ordinal)
    {
        object val = CurrentRow[ordinal];
        if (val is DateTime dt) return dt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss");
        return Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
    public override object GetValue(int ordinal)
    {
        object val = CurrentRow[ordinal];
        return val switch
        {
            ulong ul => checked((long)ul),
            decimal d when d == decimal.Truncate(d) && d >= long.MinValue && d <= long.MaxValue => (long)d,
            DateTime dt => dt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss"),
            _ => val
        };
    }
    public override int GetValues(object[] values)
    {
        int count = Math.Min(values.Length, CurrentRow.Length);
        for (int i = 0; i < count; i++) values[i] = GetValue(i);
        return count;
    }
    public override bool IsDBNull(int ordinal) => CurrentRow[ordinal] is null or DBNull;
    public override bool NextResult()
    {
        if (resultIndex + 1 >= results.Count) return false;
        resultIndex++;
        rowIndex = -1;
        return true;
    }
    public override bool Read()
    {
        if (rowIndex + 1 >= CurrentSet.Rows.Count) return false;
        rowIndex++;
        return true;
    }
    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read());
    public override IEnumerator GetEnumerator() => new DbEnumerator(this);
    public override void Close() => closed = true;
}
