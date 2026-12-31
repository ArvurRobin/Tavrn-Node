using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Storage;

/// <summary>Reads and writes the settings of the Node that are kept in the database.</summary>
internal static class NodeSettingsTable
{
    public const string NodeId = "node_id";
    public const string DisplayName = "display_name";
    public const string ConnectionsPerAddress = "connections_per_address";
    public const string EventLogId = "event_log_id";

    private const string ReadSql = "SELECT value FROM node_settings WHERE key = $key";

    private const string WriteSql = """
        INSERT INTO node_settings (key, value) VALUES ($key, $value)
        ON CONFLICT (key) DO UPDATE SET value = excluded.value
        """;

    private const string RemoveSql = "DELETE FROM node_settings WHERE key = $key";

    /// <summary>Returns the value, or nothing if it was never set.</summary>
    public static string? Read(SqliteConnection connection, string key)
    {
        return (string?)connection.ReadValue(ReadSql, ("$key", key));
    }

    /// <summary>Returns the name that the Node Admin gave the Node during the setup.</summary>
    public static string ReadDisplayName(SqliteConnection connection)
    {
        return Read(connection, DisplayName) ?? "Tavrn Node";
    }

    /// <summary>Sets the value, whether or not there was one before.</summary>
    /// <returns>How many rows changed, which is always one.</returns>
    public static int Write(SqliteConnection connection, string key, string value)
    {
        return connection.Run(WriteSql, ("$key", key), ("$value", value));
    }

    /// <returns>How many rows were deleted.</returns>
    public static int Remove(SqliteConnection connection, string key)
    {
        return connection.Run(RemoveSql, ("$key", key));
    }
}
