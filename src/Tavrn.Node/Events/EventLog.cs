using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Events;

/// <summary>
/// The list of recent changes, and the only place with its SQL. Every change that apps show must add its event within
/// the same database change. The event is then saved exactly if the change is, and apps can neither miss it nor hear of
/// something that did not happen.
/// </summary>
internal static class EventLog
{
    /// <summary>How long an app can be away and still catch up. Some events are kept a day longer.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private const string AddSql = """
        INSERT INTO event_log (kind, account_id, server_number, item_id) VALUES ($kind, $account, $server, $item)
        """;

    // SQLite keeps the last number here, also when all entries are deleted.
    private const string ReadNewestSql = "SELECT seq FROM sqlite_sequence WHERE name = 'event_log'";
    private const string ReadOldestSql = "SELECT MIN(event_id) FROM event_log";

    private const string ReadNextSql = """
        SELECT event_id, kind, account_id, server_number, item_id FROM event_log
        WHERE event_id > $after
        ORDER BY event_id LIMIT $most
        """;

    // Two queries, because each has its own index. The second part is for the Servers that the account is a member of.
    internal const string ReadMissedSql = """
        SELECT event_id, kind, account_id, server_number, item_id FROM event_log
        WHERE account_id = $account AND event_id > $after AND event_id <= $last
        UNION ALL
        SELECT event_id, kind, event_log.account_id, server_number, item_id
        FROM server_members JOIN event_log USING (server_number)
        WHERE server_members.account_id = $account AND event_log.account_id IS NULL
            AND event_id > $after AND event_id <= $last
        ORDER BY event_id LIMIT $most
        """;

    private const string FindOldMarkSql = "SELECT MAX(event_id) FROM event_marks WHERE marked_at <= $latest";
    private const string RemoveOldSql = "DELETE FROM event_log WHERE event_id <= $last";
    private const string RemoveOldMarksSql = "DELETE FROM event_marks WHERE marked_at <= $latest";
    private const string MarkSql = "INSERT OR REPLACE INTO event_marks (marked_at, event_id) VALUES ($now, $newest)";

    /// <summary>Tells the devices of an account that something about it has changed.</summary>
    /// <param name="connection">The connection of the change itself.</param>
    /// <param name="kind">What has changed.</param>
    /// <param name="account">Whose devices learn about it.</param>
    public static void Add(SqliteConnection connection, EventKind kind, AccountId account)
    {
        Add(connection, kind, account, server: null, item: null);
    }

    /// <summary>Tells all members of a Server that something has changed there.</summary>
    /// <param name="connection">The connection of the change itself.</param>
    /// <param name="kind">What has changed.</param>
    /// <param name="server">Where.</param>
    /// <param name="item">Which part of the Server, if the kind needs it.</param>
    public static void AddForServer(
        SqliteConnection connection,
        EventKind kind,
        ServerNumber server,
        long? item = null)
    {
        Add(connection, kind, account: null, server, item);
    }

    /// <summary>Tells one account that something about a Server has changed for it.</summary>
    /// <param name="connection">The connection of the change itself.</param>
    /// <param name="kind">What has changed.</param>
    /// <param name="server">Where.</param>
    /// <param name="account">Whose devices learn about it.</param>
    /// <param name="item">Which part of the Server, if the kind needs it.</param>
    public static void AddForMember(
        SqliteConnection connection,
        EventKind kind,
        ServerNumber server,
        AccountId account,
        long? item = null)
    {
        Add(connection, kind, account, server, item);
    }

    /// <summary>Returns the number of the newest event, or 0 if there was never one.</summary>
    public static long ReadNewest(SqliteConnection connection)
    {
        return connection.ReadValue(ReadNewestSql) as long? ?? 0;
    }

    /// <summary>Returns the events after this one, oldest first, for whichever account.</summary>
    public static List<StoredEvent> ReadNext(SqliteConnection connection, long after, int most)
    {
        return connection.ReadAll(ReadNextSql, ReadEvent, ("$after", after), ("$most", most));
    }

    /// <summary>Tells whether every event after this one is still in the list.</summary>
    public static bool ReachesBackTo(SqliteConnection connection, long eventId)
    {
        long oldest = connection.ReadValue(ReadOldestSql) as long? ?? ReadNewest(connection) + 1;
        return eventId >= oldest - 1;
    }

    /// <summary>Returns the events of one account and of its Servers, oldest first.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="account">Whose events.</param>
    /// <param name="after">The last event that the app has seen.</param>
    /// <param name="last">The last event to return.</param>
    /// <param name="most">How many at once.</param>
    public static List<StoredEvent> ReadMissed(
        SqliteConnection connection,
        AccountId account,
        long after,
        long last,
        int most)
    {
        return connection.ReadAll(
            ReadMissedSql,
            ReadEvent,
            ("$account", account.Value),
            ("$after", after),
            ("$last", last),
            ("$most", most));
    }

    /// <summary>Deletes what is too old, and remembers how far the list is today. Must run about once a day.</summary>
    /// <returns>How many events were deleted.</returns>
    public static int RemoveOld(SqliteConnection connection, DateTimeOffset now)
    {
        long latest = (now - Lifetime).ToUnixTimeMilliseconds();
        long last = connection.ReadValue(FindOldMarkSql, ("$latest", latest)) as long? ?? 0;
        connection.Run(RemoveOldMarksSql, ("$latest", latest));
        connection.Run(MarkSql, ("$now", now.ToUnixTimeMilliseconds()), ("$newest", ReadNewest(connection)));
        return connection.Run(RemoveOldSql, ("$last", last));
    }

    private static void Add(
        SqliteConnection connection,
        EventKind kind,
        AccountId? account,
        ServerNumber? server,
        long? item)
    {
        connection.Run(
            AddSql,
            ("$kind", (long)kind),
            ("$account", account?.Value),
            ("$server", server?.Value),
            ("$item", item));
    }

    private static StoredEvent ReadEvent(SqliteDataReader reader)
    {
        return new StoredEvent(
            reader.GetInt64(0),
            (EventKind)reader.GetInt64(1),
            reader.GetValue(2) is long account ? new AccountId(account) : null,
            reader.GetValue(3) is long server ? new ServerNumber(server) : null,
            reader.GetValue(4) as long?);
    }
}
