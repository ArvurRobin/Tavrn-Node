using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Backups;

/// <summary>The last try, if it has failed. It is forgotten with the next backup.</summary>
/// <param name="HappenedAt">In milliseconds since 1970, UTC.</param>
/// <param name="Problem">Why it has failed.</param>
internal sealed record BackupFailure(long HappenedAt, BackupProblem Problem)
{
    private const string Key = "backup_failure";

    public static BackupFailure? Read(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, Key);
        return stored is null ? null : JsonSerializer.Deserialize(stored, BackupJson.Default.BackupFailure);
    }

    public static void Forget(SqliteConnection connection)
    {
        NodeSettingsTable.Remove(connection, Key);
    }

    public void Write(SqliteConnection connection)
    {
        NodeSettingsTable.Write(connection, Key, JsonSerializer.Serialize(this, BackupJson.Default.BackupFailure));
    }
}
