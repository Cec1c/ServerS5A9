using System.Data.Common;
using System.Globalization;

namespace DfoServer.Persistence;

internal sealed record AdminPage<T>(T[] Items, long Total, int Page, int PageSize);
// The login name is the string primary key; there is no separate numeric account ID.
internal sealed record AdminAccount(string AccountId, string Username, bool Disabled, long Revision, long Characters);
internal sealed record AdminCharacter(int Id, string AccountId, int Slot, string Name, int Job, int GrowType, int Level, long Gold, long Revision);
internal sealed record AdminActivity(long SuccessfulLogins, long FailedLogins, long ActiveAccounts, long DungeonClears, long ActiveCharacters);
internal sealed record AdminCounts(long Accounts, long Characters, long DisabledAccounts, AdminActivity Recent24Hours);

// Read-only SQL shared by SQLite and MariaDbCompatConnection; never reads credentials or takes owner leases.
internal sealed class GmAdminQueries(string path)
{
    readonly SqliteGameDatabase database = new(path);

    internal AdminCounts Counts(DateTimeOffset now)
    {
        using var db = database.Open();
        long Count(string sql, bool window = false)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            if (window)
            {
                cmd.Parameters.AddWithValue("$from", now.AddHours(-24).ToUnixTimeSeconds());
                cmd.Parameters.AddWithValue("$to", now.ToUnixTimeSeconds());
            }
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        const string logins = " FROM gm_login_history WHERE created_at_utc >= $from AND created_at_utc <= $to";
        const string clears = " FROM gm_dungeon_clear_history WHERE cleared_at_utc >= $from AND cleared_at_utc <= $to";
        return new(Count("SELECT COUNT(*) FROM accounts"), Count("SELECT COUNT(*) FROM characters"),
            Count("SELECT COUNT(*) FROM accounts WHERE disabled <> 0"),
            new(Count("SELECT COUNT(*)" + logins + " AND succeeded = 1", true),
                Count("SELECT COUNT(*)" + logins + " AND succeeded = 0", true),
                Count("SELECT COUNT(DISTINCT account)" + logins + " AND succeeded = 1", true),
                Count("SELECT COUNT(*)" + clears, true), Count("SELECT COUNT(DISTINCT character_id)" + clears, true)));
    }

    internal AdminPage<AdminAccount> Accounts(string? query, bool? disabled, int page, int pageSize)
    {
        ValidatePage(page, pageSize);
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        var filters = new List<string>();
        if (!string.IsNullOrEmpty(query))
        {
            filters.Add("LOWER(a.account_id) LIKE $q ESCAPE '!'");
            cmd.Parameters.AddWithValue("$q", Pattern(query));
        }
        if (disabled.HasValue)
        {
            filters.Add("a.disabled = $disabled");
            cmd.Parameters.AddWithValue("$disabled", disabled.Value ? 1 : 0);
        }
        string where = filters.Count == 0 ? "" : " WHERE " + string.Join(" AND ", filters);
        cmd.CommandText = "SELECT COUNT(*) FROM accounts a" + where;
        long total = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        cmd.CommandText = "SELECT a.account_id,a.disabled,a.revision,(SELECT COUNT(*) FROM characters c WHERE c.account=a.account_id) FROM accounts a" +
            where + " ORDER BY a.account_id LIMIT $limit OFFSET $offset";
        PageParameters(cmd, page, pageSize);
        using var reader = cmd.ExecuteReader();
        var rows = new List<AdminAccount>();
        while (reader.Read())
            rows.Add(new(reader.GetString(0), reader.GetString(0), reader.GetInt32(1) != 0, reader.GetInt64(2), reader.GetInt64(3)));
        return new([.. rows], total, page, pageSize);
    }

    internal AdminPage<AdminCharacter> Characters(string? query, string? accountId, int page, int pageSize)
    {
        ValidatePage(page, pageSize);
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        var filters = new List<string>();
        if (!string.IsNullOrEmpty(query))
        {
            filters.Add("(c.id = $id OR LOWER(c.name) LIKE $q ESCAPE '!' OR LOWER(c.account) LIKE $q ESCAPE '!')");
            cmd.Parameters.AddWithValue("$id", int.TryParse(query, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : -1);
            cmd.Parameters.AddWithValue("$q", Pattern(query));
        }
        if (!string.IsNullOrEmpty(accountId))
        {
            filters.Add("c.account = $account");
            cmd.Parameters.AddWithValue("$account", accountId.ToLowerInvariant());
        }
        string where = filters.Count == 0 ? "" : " WHERE " + string.Join(" AND ", filters);
        cmd.CommandText = "SELECT COUNT(*) FROM characters c" + where;
        long total = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        cmd.CommandText = "SELECT c.id,c.account,c.slot,c.name,c.job,c.grow_type,c.level,c.gold,c.revision FROM characters c" +
            where + " ORDER BY c.id LIMIT $limit OFFSET $offset";
        PageParameters(cmd, page, pageSize);
        using var reader = cmd.ExecuteReader();
        var rows = new List<AdminCharacter>();
        while (reader.Read())
            rows.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3), reader.GetInt32(4),
                reader.GetInt32(5), reader.GetInt32(6), reader.GetInt64(7), reader.GetInt64(8)));
        return new([.. rows], total, page, pageSize);
    }

    static string Pattern(string query) => "%" + query.ToLowerInvariant().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
    static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(page));
    }
    static void PageParameters(DbCommand cmd, int page, int pageSize)
    {
        cmd.Parameters.AddWithValue("$limit", pageSize);
        cmd.Parameters.AddWithValue("$offset", ((long)page - 1) * pageSize);
    }
}
