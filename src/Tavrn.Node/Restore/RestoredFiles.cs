using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Backups;
using Tavrn.Node.Identity;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Restore;

/// <summary>Exchanges the files of the Node for restored ones.</summary>
internal static class RestoredFiles
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void CreateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, OwnerOnly);
        }
    }

    /// <summary>Moves the restored files into the data folder, and what was there into another folder.</summary>
    /// <returns>The folder with the old files, or nothing if there were none.</returns>
    public static string? TakeOver(string prepared, DataFolder dataFolder, DateTimeOffset now)
    {
        string time = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string replaced = Path.Combine(dataFolder.Path, "replaced-" + time);

        // The settings belong to the machine, for example the port. Those of the backup only help where there are none.
        if (File.Exists(dataFolder.SettingsFile))
        {
            File.Delete(Path.Combine(prepared, Path.GetFileName(dataFolder.SettingsFile)));
        }

        // The database goes first and comes last. If the power fails in between, the Node does not start with half of
        // it, and the command can run again.
        string database = Path.GetFileName(dataFolder.DatabaseFile);
        string[] old = [database, database + "-wal", database + "-shm", .. NodeKeyStore.AllNames];
        bool hasOld = false;
        foreach (string name in old.Where(name => File.Exists(Path.Combine(dataFolder.Path, name))))
        {
            CreateFolder(replaced);
            File.Move(Path.Combine(dataFolder.Path, name), Path.Combine(replaced, name));
            hasOld = true;
        }

        foreach (string path in Directory.GetFiles(prepared).OrderBy(path => Path.GetFileName(path) == database))
        {
            File.Move(path, Path.Combine(dataFolder.Path, Path.GetFileName(path)));
        }

        return hasOld ? replaced : null;
    }

    /// <summary>Returns the list of deletions of the Node on this machine, if its database can still be read.</summary>
    public static List<Deletion>? ReadDeletions(DataFolder dataFolder, string nodeId)
    {
        if (!File.Exists(dataFolder.DatabaseFile))
        {
            return null;
        }

        try
        {
            // Not "read only", because SQLite may have to finish what a crash has interrupted.
            using var connection = new SqliteConnection(
                $"Data Source={dataFolder.DatabaseFile};Mode=ReadWrite;Pooling=False");
            connection.Open();
            return NodeSettingsTable.Read(connection, NodeSettingsTable.NodeId) == nodeId
                ? DeletionStore.List(connection)
                : null;
        }
        catch (SqliteException)
        {
            // Damaged, which may be why someone restores a backup.
            return null;
        }
    }
}
