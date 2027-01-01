using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for accounts that may not join a Server again.</summary>
internal static class BanStore
{
    private const string FindSql = """
        SELECT reason FROM server_bans WHERE server_number = $server AND account_id = $account
        """;

    private const string AddSql = """
        INSERT INTO server_bans (server_number, account_id, reason, banned_at)
        VALUES ($server, $account, $reason, $now)
        """;

    private const string LiftSql = "DELETE FROM server_bans WHERE server_number = $server AND account_id = $account";

    private const string ListSql = """
        SELECT account_id, COALESCE(username, ''), reason, banned_at FROM server_bans JOIN accounts USING (account_id)
        WHERE server_number = $server ORDER BY banned_at DESC LIMIT $most
        """;

    /// <summary>Returns why the account is banned, or nothing if it is not.</summary>
    public static string? Find(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return (string?)connection.ReadValue(FindSql, ("$server", server.Value), ("$account", account.Value));
    }

    public static void Add(SqliteConnection connection, ServerNumber server, AccountId account, string reason, long now)
    {
        connection.Run(
            AddSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$reason", reason),
            ("$now", now));
    }

    /// <returns>False if the account was not banned.</returns>
    public static bool Lift(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.Run(LiftSql, ("$server", server.Value), ("$account", account.Value)) == 1;
    }

    public static List<Ban> List(SqliteConnection connection, ServerNumber server, int most)
    {
        return connection.ReadAll(ListSql, Read, ("$server", server.Value), ("$most", most));
    }

    private static Ban Read(SqliteRow row)
    {
        return new Ban
        {
            AccountId = (ulong)row.GetInt64(0),
            Username = row.GetString(1),
            Reason = row.GetString(2),
            BannedAtMs = (ulong)row.GetInt64(3),
        };
    }
}
