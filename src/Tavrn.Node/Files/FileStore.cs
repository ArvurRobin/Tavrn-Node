using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Files;

/// <summary>
/// SQL for the content of files. It belongs to the whole Node, because the same content is stored only once. Nobody can
/// ask for it directly, only for a file of a message or for an item.
/// </summary>
internal static class FileStore
{
    private const string FindSql = "SELECT file_number FROM files WHERE hash = $hash";
    private const string AddSql = "INSERT INTO files (hash, size) VALUES ($hash, $size) RETURNING file_number";

    private const string ListUnusedSql = """
        SELECT file_number, hash FROM files WHERE use_count = 0 ORDER BY file_number LIMIT $most
        """;

    private const string RemoveSql = "DELETE FROM files WHERE file_number = $file";

    private const string ListSql = """
        SELECT file_number, hash, size FROM files WHERE file_number > $after ORDER BY file_number LIMIT $most
        """;

    private const string ReadStoredBytesSql = "SELECT stored_bytes FROM servers WHERE server_number = $server";

    /// <summary>Returns the number of this content, which is a new one if the Node does not have it yet.</summary>
    public static long FindOrAdd(SqliteConnection connection, byte[] hash, long size)
    {
        return connection.ReadValue(FindSql, ("$hash", hash)) as long?
            ?? (long)connection.ReadValue(AddSql, ("$hash", hash), ("$size", size))!;
    }

    /// <summary>Tells whether the database knows this content.</summary>
    public static bool IsKnown(SqliteConnection connection, byte[] hash)
    {
        return connection.ReadValue(FindSql, ("$hash", hash)) is not null;
    }

    /// <summary>Lists content that nothing uses any more.</summary>
    public static List<StoredFile> ListUnused(SqliteConnection connection, int most)
    {
        return connection.ReadAll(
            ListUnusedSql,
            row => new StoredFile(row.GetInt64(0), row.GetBytes(1), Size: 0),
            ("$most", most));
    }

    public static void Remove(SqliteConnection connection, long fileNumber)
    {
        connection.Run(RemoveSql, ("$file", fileNumber));
    }

    /// <summary>Lists the content of the whole Node, a part at a time.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="after">The last number of the part before, or 0.</param>
    /// <param name="most">How many at once.</param>
    public static List<StoredFile> List(SqliteConnection connection, long after, int most)
    {
        return connection.ReadAll(
            ListSql,
            row => new StoredFile(row.GetInt64(0), row.GetBytes(1), row.GetInt64(2)),
            ("$after", after),
            ("$most", most));
    }

    /// <summary>Returns how much storage a Server uses, also for files that are still on their way.</summary>
    public static long ReadStoredBytes(SqliteConnection connection, ServerNumber server)
    {
        return (long)connection.ReadValue(ReadStoredBytesSql, ("$server", server.Value))!;
    }
}
