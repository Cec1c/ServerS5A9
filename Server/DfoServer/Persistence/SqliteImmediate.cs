using System.Data.Common;
using DfoServer.Game.Accounts;
using DfoServer.Game.Characters;
using DfoServer.GameWorld.Towns;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace DfoServer.Persistence;

// 引导候战低延迟独立提交路径：
// - SQLite 下沿用 0ms busy_timeout + raw API；
// - MariaDB 下在独立短超时连接（innodb_lock_wait_timeout=1）上直接执行原子 UPDATE 事务。
internal static class SqliteImmediate
{
    internal const int BusyBudgetMilliseconds = 0;

    internal static void BeginImmediate(DbConnection connection)
    {
        if (connection is MariaDbCompatConnection maria)
        {
            using var cmd = maria.Inner.CreateCommand();
            cmd.CommandText = "START TRANSACTION";
            cmd.ExecuteNonQuery();
            return;
        }
        Step((SqliteConnection)connection, "BEGIN IMMEDIATE", static _ => { }, raw.SQLITE_DONE);
    }

    internal static int UpdateTown(DbConnection connection, AccountOwners.Lease owner, Character expected, Location position, Location? returnPoint)
    {
        if (connection is MariaDbCompatConnection)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                UPDATE characters SET revision=revision+1,town=$town,area=$area,x=$x,y=$y,direction=$direction,
                  return_town=$rtown,return_area=$rarea,return_x=$rx,return_y=$ry,return_direction=$rdirection
                WHERE id=$id AND account=$account AND revision=$revision
                """;
            cmd.Parameters.AddWithValue("$town", position.Town);
            cmd.Parameters.AddWithValue("$area", position.Area);
            cmd.Parameters.AddWithValue("$x", position.X);
            cmd.Parameters.AddWithValue("$y", position.Y);
            cmd.Parameters.AddWithValue("$direction", position.Direction);
            cmd.Parameters.AddWithValue("$rtown", (object?)returnPoint?.Town ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$rarea", (object?)returnPoint?.Area ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$rx", (object?)returnPoint?.X ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ry", (object?)returnPoint?.Y ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$rdirection", (object?)returnPoint?.Direction ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", expected.Id);
            cmd.Parameters.AddWithValue("$account", owner.Account);
            cmd.Parameters.AddWithValue("$revision", expected.Revision);
            return cmd.ExecuteNonQuery();
        }

        var sqlite = (SqliteConnection)connection;
        int changes = 0;
        Step(sqlite, """
            UPDATE characters SET revision=revision+1,town=$town,area=$area,x=$x,y=$y,direction=$direction,
              return_town=$rtown,return_area=$rarea,return_x=$rx,return_y=$ry,return_direction=$rdirection
            WHERE id=$id AND account=$account AND revision=$revision
            """, stmt =>
        {
            Bind(stmt, "$town", position.Town);
            Bind(stmt, "$area", position.Area);
            Bind(stmt, "$x", position.X);
            Bind(stmt, "$y", position.Y);
            Bind(stmt, "$direction", position.Direction);
            Bind(stmt, "$rtown", returnPoint?.Town);
            Bind(stmt, "$rarea", returnPoint?.Area);
            Bind(stmt, "$rx", returnPoint?.X);
            Bind(stmt, "$ry", returnPoint?.Y);
            Bind(stmt, "$rdirection", returnPoint?.Direction);
            Bind(stmt, "$id", expected.Id);
            Bind(stmt, "$account", owner.Account);
            Bind(stmt, "$revision", expected.Revision);
        }, raw.SQLITE_DONE);
        changes = raw.sqlite3_changes(sqlite.Handle);
        return changes;
    }

    internal static void Commit(DbConnection connection)
    {
        if (connection is MariaDbCompatConnection maria)
        {
            using var cmd = maria.Inner.CreateCommand();
            cmd.CommandText = "COMMIT";
            cmd.ExecuteNonQuery();
            return;
        }
        Step((SqliteConnection)connection, "COMMIT", static _ => { }, raw.SQLITE_DONE);
    }

    internal static void Rollback(DbConnection connection)
    {
        if (connection is MariaDbCompatConnection maria)
        {
            try
            {
                using var cmd = maria.Inner.CreateCommand();
                cmd.CommandText = "ROLLBACK";
                cmd.ExecuteNonQuery();
            }
            catch (Exception) { }
            return;
        }
        try { Step((SqliteConnection)connection, "ROLLBACK", static _ => { }, raw.SQLITE_DONE); }
        catch (SqliteException) { }
    }

    internal static void ProbeRead(DbConnection connection)
    {
        if (connection is MariaDbCompatConnection maria)
        {
            using var cmd = maria.Inner.CreateCommand();
            cmd.CommandText = "SELECT 1";
            _ = cmd.ExecuteScalar();
            return;
        }
        Step((SqliteConnection)connection, "SELECT 1", static _ => { }, raw.SQLITE_ROW);
    }

    static void Bind(sqlite3_stmt stmt, string name, int value) =>
        raw.sqlite3_bind_int(stmt, Index(stmt, name), value).Throw(stmt);

    static void Bind(sqlite3_stmt stmt, string name, int? value)
    {
        int index = Index(stmt, name);
        int rc = value is { } found ? raw.sqlite3_bind_int(stmt, index, found) : raw.sqlite3_bind_null(stmt, index);
        rc.Throw(stmt);
    }

    static void Bind(sqlite3_stmt stmt, string name, long value) =>
        raw.sqlite3_bind_int64(stmt, Index(stmt, name), value).Throw(stmt);

    static void Bind(sqlite3_stmt stmt, string name, string value) =>
        raw.sqlite3_bind_text(stmt, Index(stmt, name), value).Throw(stmt);

    static int Index(sqlite3_stmt stmt, string name)
    {
        int index = raw.sqlite3_bind_parameter_index(stmt, name);
        if (index == 0) throw new InvalidOperationException("缺少参数 " + name);
        return index;
    }

    static void Step(SqliteConnection connection, string sql, Action<sqlite3_stmt> bind, int expected)
    {
        int rc = raw.sqlite3_prepare_v2(connection.Handle, sql, out sqlite3_stmt stmt, out _);
        if (rc != raw.SQLITE_OK) Throw(connection, rc);
        try
        {
            bind(stmt);
            rc = raw.sqlite3_step(stmt);
            if (rc == expected) return;
            Throw(connection, rc);
        }
        finally
        {
            raw.sqlite3_finalize(stmt);
        }
    }

    static void Throw(this int rc, sqlite3_stmt stmt)
    {
        if (rc == raw.SQLITE_OK) return;
        throw new SqliteException("SQLite Error " + rc + ": '" + raw.sqlite3_errmsg(raw.sqlite3_db_handle(stmt)).utf8_to_string() + "'.", rc);
    }

    static void Throw(SqliteConnection connection, int rc) =>
        throw new SqliteException("SQLite Error " + rc + ": '" + raw.sqlite3_errmsg(connection.Handle).utf8_to_string() + "'.", rc);
}
