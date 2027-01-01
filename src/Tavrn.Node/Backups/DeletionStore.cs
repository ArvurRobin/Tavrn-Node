using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Backups;

/// <summary>SQL for the list of deletions. Most entries are added by the database itself, see schema change 16.</summary>
internal static class DeletionStore
{
    private const string AddMessageSql = """
        INSERT INTO deletions (kind, server_number, item_id) VALUES (1, $server, $message)
        """;

    private const string ListSql = """
        SELECT deletion_id, kind, server_number, item_id, account_id, happened_at, flag, noted_at
        FROM deletions ORDER BY deletion_id
        """;

    private const string AddSql = """
        INSERT INTO deletions (
            deletion_id, kind, server_number, item_id, account_id, happened_at, flag, noted_at)
        VALUES ($id, $kind, $server, $item, $account, $happenedAt, $flag, $notedAt)
        """;

    // The counter stays when the list becomes empty, so a number is never used twice.
    private const string ReadNewestSql = "SELECT seq FROM sqlite_sequence WHERE name = 'deletions'";
    private const string ReadOldestSql = "SELECT MIN(deletion_id) FROM deletions";

    private const string RemoveOldSql = """
        DELETE FROM deletions WHERE deletion_id <= $newest AND noted_at <= $latest
        """;

    private const string RemoveAfterSql = "DELETE FROM deletions WHERE deletion_id > $newest";

    public static void AddMessage(SqliteConnection connection, ServerNumber server, long message)
    {
        connection.Run(AddMessageSql, ("$server", server.Value), ("$message", message));
    }

    /// <summary>Returns the number of the newest entry ever, or 0.</summary>
    public static long ReadNewest(SqliteConnection connection)
    {
        return connection.ReadValue(ReadNewestSql) as long? ?? 0;
    }

    /// <summary>Returns the number of the oldest entry that is left, or 0.</summary>
    public static long ReadOldest(SqliteConnection connection)
    {
        return connection.ReadValue(ReadOldestSql) as long? ?? 0;
    }

    public static List<Deletion> List(SqliteConnection connection)
    {
        return connection.ReadAll(ListSql, reader => new Deletion(
            reader.GetInt64(0),
            (DeletionKind)reader.GetInt64(1),
            reader.GetValue(2) as long?,
            reader.GetValue(3) as long?,
            reader.GetValue(4) as long?,
            reader.GetValue(5) as long?,
            reader.GetBoolean(6),
            reader.GetInt64(7)));
    }

    /// <summary>Forgets entries that no backup needs any more.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="newest">What the oldest backup already knows.</param>
    /// <param name="latest">Entries after this time stay, in case a backup lies somewhere else.</param>
    /// <returns>How many entries were removed.</returns>
    public static int RemoveOld(SqliteConnection connection, long newest, long latest)
    {
        return connection.Run(RemoveOldSql, ("$newest", newest), ("$latest", latest));
    }

    /// <summary>Replaces everything after an entry.</summary>
    public static void ReplaceAfter(SqliteConnection connection, long newest, IEnumerable<Deletion> deletions)
    {
        connection.Run(RemoveAfterSql, ("$newest", newest));
        foreach (Deletion deletion in deletions)
        {
            connection.Run(
                AddSql,
                ("$id", deletion.Id),
                ("$kind", (long)deletion.Kind),
                ("$server", deletion.Server),
                ("$item", deletion.Item),
                ("$account", deletion.Account),
                ("$happenedAt", deletion.HappenedAt),
                ("$flag", deletion.Flag ? 1 : 0),
                ("$notedAt", deletion.NotedAt));
        }
    }
}
