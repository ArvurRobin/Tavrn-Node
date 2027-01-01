using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.ActionLogs;

/// <summary>
/// The logs of what people with special rights have done, and the only place with their SQL. Each Server has one, and
/// the Node has one. An entry is added within the same database change as the action, so none can be missing.
/// </summary>
internal static class ActionLogStore
{
    private const string AddSql = """
        INSERT INTO action_log (
            server_number, happened_at, action, actor_id, is_by_node_admin, account_id, subject, reason)
        VALUES ($server, $now, $action, $actor, $byNodeAdmin, $account, $subject, $reason)
        """;

    // "IS" also finds the entries without a Server, which are the log of the Node.
    private const string ReadSql = """
        SELECT entry_id, happened_at, action, actor_id, COALESCE(actors.username, ''), is_by_node_admin,
            COALESCE(action_log.account_id, 0), COALESCE(others.username, ''), subject, reason
        FROM action_log
        JOIN accounts AS actors ON actors.account_id = actor_id
        LEFT JOIN accounts AS others ON others.account_id = action_log.account_id
        WHERE server_number IS $server AND entry_id < $before
        ORDER BY entry_id DESC LIMIT $most
        """;

    private const string RemoveOldSql = """
        DELETE FROM action_log WHERE server_number IS $server AND happened_at <= $latest
        """;

    /// <summary>Adds an entry.</summary>
    /// <param name="connection">The connection of the action itself.</param>
    /// <param name="server">In whose log. Nothing stands for the log of the Node.</param>
    /// <param name="action">What was done, by whom and why.</param>
    /// <param name="now">In milliseconds since 1970, UTC.</param>
    public static void Add(SqliteConnection connection, ServerNumber? server, ActionEntry action, long now)
    {
        connection.Run(
            AddSql,
            ("$server", server?.Value),
            ("$now", now),
            ("$action", (long)action.Action),
            ("$actor", action.Actor.Value),
            ("$byNodeAdmin", action.IsByNodeAdmin ? 1 : 0),
            ("$account", action.Account?.Value),
            ("$subject", action.Subject),
            ("$reason", action.Reason));
    }

    /// <summary>Returns a page of a log, the newest entries first.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="server">Whose log. Nothing stands for the log of the Node.</param>
    /// <param name="before">Only entries older than this one, or 0 for the newest.</param>
    /// <param name="most">How many entries.</param>
    public static ActionLog Read(SqliteConnection connection, ServerNumber? server, long before, int most)
    {
        // One more than shown, which tells whether there are more.
        List<LogEntry> entries = connection.ReadAll(
            ReadSql,
            ReadEntry,
            ("$server", server?.Value),
            ("$before", before == 0 ? long.MaxValue : before),
            ("$most", most + 1));
        return new ActionLog { Entries = { entries.Take(most) }, HasMore = entries.Count > most };
    }

    /// <summary>Deletes the entries of one log from this time or earlier.</summary>
    /// <returns>How many entries were deleted.</returns>
    public static int RemoveOld(SqliteConnection connection, ServerNumber? server, long latest)
    {
        return connection.Run(RemoveOldSql, ("$server", server?.Value), ("$latest", latest));
    }

    private static LogEntry ReadEntry(SqliteDataReader reader)
    {
        return new LogEntry
        {
            EntryId = (ulong)reader.GetInt64(0),
            HappenedAtMs = (ulong)reader.GetInt64(1),
            Action = (LoggedAction)reader.GetInt64(2),
            ActorId = (ulong)reader.GetInt64(3),
            ActorName = reader.GetString(4),
            IsByNodeAdmin = reader.GetBoolean(5),
            AccountId = (ulong)reader.GetInt64(6),
            AccountName = reader.GetString(7),
            Subject = reader.GetString(8),
            Reason = reader.GetString(9),
        };
    }
}
