using System.Text;
using MySqlConnector;

namespace DfoServer.Persistence;

// MariaDB 10.11 启动初始化、连接串规范化与 schema_meta 版本校验（与 SaveVersion = 225 严格对齐）。
internal static class MariaDbDatabaseBootstrap
{
    static readonly object Gate = new();
    static readonly HashSet<string> InitializedKeys = new(StringComparer.Ordinal);

    internal static string NormalizeConnectionString(string rawConnectionString, int commandTimeoutSeconds = 30)
    {
        var builder = new MySqlConnectionStringBuilder(rawConnectionString)
        {
            Pooling = true,
            MinimumPoolSize = Math.Max(4u, new MySqlConnectionStringBuilder(rawConnectionString).MinimumPoolSize),
            MaximumPoolSize = Math.Max(64u, new MySqlConnectionStringBuilder(rawConnectionString).MaximumPoolSize),
            DefaultCommandTimeout = (uint)Math.Max(1, commandTimeoutSeconds),
            // 保持 Matched Rows 语义，使 UPDATE WHERE 条件命中时即使值不变也返回 1，与 SQLite 一致。
            UseAffectedRows = false,
            AllowUserVariables = true,
            CharacterSet = "utf8mb4",
            TreatTinyAsBoolean = false
        };
        return builder.ConnectionString;
    }

    internal static string Initialize(string rawConnectionString, MariaDbSchemaCheckMode mode, string? schemaPath = null)
    {
        string normalized = NormalizeConnectionString(rawConnectionString);
        var builder = new MySqlConnectionStringBuilder(normalized);
        string initKey = $"{builder.Server}:{builder.Port}/{builder.Database}";

        lock (Gate)
        {
            if (InitializedKeys.Contains(initKey))
                return normalized;

            using var conn = new MySqlConnection(normalized);
            conn.Open();
            ConfigureSession(conn);

            int? existingVersion = TryReadSaveVersion(conn);
            if (existingVersion is { } version)
            {
                if (version != SqliteMigrations.CurrentVersion)
                {
                    throw new InvalidDataException(
                        $"MariaDB 数据库 {builder.Database} 的 schema_meta.save_version={version} 与程序要求 {SqliteMigrations.CurrentVersion} 不一致；请先完成迁移或升级。");
                }
            }
            else
            {
                int existingTables = CountUserTables(conn);
                if (existingTables > 0)
                {
                    throw new InvalidDataException(
                        $"MariaDB 数据库 {builder.Database} 已存在 {existingTables} 张表但缺少 schema_meta 版本记录，拒绝自动覆盖。");
                }
                if (mode == MariaDbSchemaCheckMode.Strict)
                {
                    throw new InvalidDataException(
                        $"MariaDB 数据库 {builder.Database} 尚未初始化且当前为 Strict 模式，请先导入 mariadb_schema.sql 或使用 AutoInit。");
                }
                string ddl = ReadSchema(schemaPath);
                ExecuteSchemaScript(conn, ddl);
                WriteSaveVersion(conn, SqliteMigrations.CurrentVersion, SqliteMigrations.BaselineId);
            }

            InitializedKeys.Add(initKey);
        }
        return normalized;
    }

    internal static void ResetInitializationCache()
    {
        lock (Gate) InitializedKeys.Clear();
    }

    internal static void ReleasePools() => MySqlConnection.ClearAllPools();

    internal static void ConfigureSession(MySqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SET SESSION sql_mode='STRICT_TRANS_TABLES,ERROR_FOR_DIVISION_BY_ZERO,NO_AUTO_CREATE_USER,NO_ENGINE_SUBSTITUTION', SESSION foreign_keys=ON";
        // MariaDB 外键系统变量名为 foreign_key_checks
        cmd.CommandText = "SET SESSION sql_mode='STRICT_TRANS_TABLES,ERROR_FOR_DIVISION_BY_ZERO,NO_AUTO_CREATE_USER,NO_ENGINE_SUBSTITUTION', SESSION foreign_key_checks=1, SESSION time_zone='+00:00'";
        cmd.ExecuteNonQuery();
    }

    static int? TryReadSaveVersion(MySqlConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'schema_meta'";
        if (Convert.ToInt64(check.ExecuteScalar()) == 0) return null;

        using var read = conn.CreateCommand();
        read.CommandText = "SELECT save_version FROM schema_meta WHERE id = 1";
        object? value = read.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToInt32(value);
    }

    static int CountUserTables(MySqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    static void WriteSaveVersion(MySqlConnection conn, int version, string baselineId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO schema_meta(id, save_version, baseline_id, updated_at)
            VALUES(1, @version, @baseline, @now)
            ON DUPLICATE KEY UPDATE save_version=VALUES(save_version), baseline_id=VALUES(baseline_id), updated_at=VALUES(updated_at)
            """;
        cmd.Parameters.AddWithValue("@version", version);
        cmd.Parameters.AddWithValue("@baseline", baselineId);
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        cmd.ExecuteNonQuery();
    }

    // 支持 DELIMITER 切换（如触发器块的 DELIMITER // ... END// DELIMITER ;）
    internal static void ExecuteSchemaScript(MySqlConnection conn, string script)
    {
        string delimiter = ";";
        var buffer = new StringBuilder();
        using var reader = new StringReader(script);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("--", StringComparison.Ordinal) && buffer.Length == 0)
                continue;
            if (trimmed.StartsWith("DELIMITER ", StringComparison.OrdinalIgnoreCase))
            {
                delimiter = trimmed["DELIMITER ".Length..].Trim();
                continue;
            }
            if (trimmed.Length == 0 && buffer.Length == 0)
                continue;

            buffer.AppendLine(line);
            string current = buffer.ToString().TrimEnd();
            if (current.EndsWith(delimiter, StringComparison.Ordinal))
            {
                string statement = current[..^delimiter.Length].Trim();
                buffer.Clear();
                if (statement.Length == 0) continue;
                using var cmd = conn.CreateCommand();
                cmd.CommandTimeout = 120;
                cmd.CommandText = statement;
                cmd.ExecuteNonQuery();
            }
        }
        string remaining = buffer.ToString().Trim();
        if (remaining.Length > 0)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 120;
            cmd.CommandText = remaining;
            cmd.ExecuteNonQuery();
        }
    }

    static string ReadSchema(string? explicitPath)
    {
        string path = explicitPath ?? Path.Combine(AppContext.BaseDirectory, "Sqlite", "mariadb_schema.sql");
        if (explicitPath is not null || File.Exists(path))
            return File.ReadAllText(path);
        using var stream = typeof(MariaDbDatabaseBootstrap).Assembly.GetManifestResourceStream("DfoServer.Sqlite.mariadb_schema.sql")
            ?? throw new InvalidDataException("程序缺少内置 MariaDB 数据库结构 DfoServer.Sqlite.mariadb_schema.sql");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
