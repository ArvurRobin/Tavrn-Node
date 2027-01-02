using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Servers;

/// <summary>SQL for members who may not write or speak for a while.</summary>
internal static class TimeOutStore
{
    private const string FindSql = """
        SELECT reason, ends_at FROM server_time_outs
        WHERE server_number = $server AND account_id = $account AND ends_at > $now
        """;

    private const string SetSql = """
        INSERT INTO server_time_outs (server_number, account_id, reason, ends_at)
        VALUES ($server, $account, $reason, $endsAt)
        ON CONFLICT (server_number, account_id) DO UPDATE SET reason = excluded.reason, ends_at = excluded.ends_at
        """;

    private const string EndSql = """
        DELETE FROM server_time_outs WHERE server_number = $server AND account_id = $account AND ends_at > $now
        """;

    private const string RemoveOldSql = "DELETE FROM server_time_outs WHERE ends_at <= $now";

    /// <summary>Returns the time-out that holds at the moment, or nothing.</summary>
    public static TimeOut? Find(SqliteConnection connection, ServerNumber server, AccountId account, long now)
    {
        return connection.ReadFirst(
            FindSql,
            row => new TimeOut(row.GetString(0), row.GetInt64(1)),
            ("$server", server.Value),
            ("$account", account.Value),
            ("$now", now));
    }

    public static void Set(SqliteConnection connection, ServerNumber server, AccountId account, TimeOut timeOut)
    {
        connection.Run(
            SetSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$reason", timeOut.Reason),
            ("$endsAt", timeOut.EndsAt));
    }

    /// <returns>False if there was no time-out.</returns>
    public static bool End(SqliteConnection connection, ServerNumber server, AccountId account, long now)
    {
        return connection.Run(
            EndSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$now", now)) == 1;
    }

    public static int RemoveOld(SqliteConnection connection, long now)
    {
        return connection.Run(RemoveOldSql, ("$now", now));
    }
}
