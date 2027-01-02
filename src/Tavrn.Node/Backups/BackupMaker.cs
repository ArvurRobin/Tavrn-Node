using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Storage;
using Tavrn.Hosting.Updates;
using Tavrn.Node.Identity;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Backups;

/// <summary>Makes one backup: a copy of the running database, tested, compressed, encrypted and read back.</summary>
internal sealed class BackupMaker
{
    public const string Program = "tavrn-node";

    // The copy, and the files for changes that SQLite may need beside it.
    private const double SpaceFactor = 1.1;
    private const string ReadSchemaVersionSql = "SELECT MAX(number) FROM schema_version";

    private readonly DataFolder _dataFolder;
    private readonly NodeKeys _keys;

    public BackupMaker(DataFolder dataFolder, NodeKeys keys)
    {
        _dataFolder = dataFolder;
        _keys = keys;
    }

    /// <summary>The copy of the database. It is not encrypted, so it never leaves the data folder.</summary>
    private string CopyPath => Path.Combine(_dataFolder.Path, "backup-copy.db");

    /// <summary>Creates a backup in the folder. Blocks the thread, possibly for minutes.</summary>
    /// <param name="folder">Where the backups are.</param>
    /// <param name="files">Copies the uploaded files beside them.</param>
    /// <param name="now">Names the backup.</param>
    /// <param name="pace">How fast to work.</param>
    /// <exception cref="IOException">A file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The Node may not write into the folder.</exception>
    /// <exception cref="OperationCanceledException">The Node is being stopped.</exception>
    public BackupProblem Create(BackupFolder folder, FileBackup files, DateTimeOffset now, Pace pace)
    {
        Directory.CreateDirectory(folder.Path);
        if (!HasSpace(folder.Path) || !HasSpace(_dataFolder.Path))
        {
            return BackupProblem.DiskFull;
        }

        try
        {
            DatabaseCopy.Create(_dataFolder.DatabaseFile, CopyPath, pace);
            if (!DatabaseCopy.IsIntact(CopyPath, pace))
            {
                return BackupProblem.DatabaseDamaged;
            }

            using (SqliteConnection copy = OpenCopy())
            {
                if (!HasSpace(folder.Path, files.FindMissing(copy, pace)))
                {
                    return BackupProblem.DiskFull;
                }
            }

            // The files come first, so that no backup is there without them.
            files.AddMissing(pace);
            BackupFile.Write(folder.PathFor(now), Describe(now), ListParts(), _keys.BackupKey, pace);
            return BackupProblem.None;
        }
        finally
        {
            RemoveCopy();
        }
    }

    /// <summary>Removes what a power cut during a backup has left behind.</summary>
    public void RemoveCopy()
    {
        File.Delete(CopyPath);
        File.Delete(CopyPath + "-journal");
    }

    /// <summary>Describes a file of this Node.</summary>
    /// <param name="connection">The database as the file contains it.</param>
    /// <param name="now">The moment that the file shows.</param>
    public static BackupManifest Describe(SqliteConnection connection, DateTimeOffset now)
    {
        return new BackupManifest(
            BackupManifest.CurrentFormat,
            Program,
            NodeSettingsTable.Read(connection, NodeSettingsTable.NodeId)!,
            ReleaseVersion.Of(typeof(BackupMaker).Assembly).ToString(),
            (long)connection.ReadValue(ReadSchemaVersionSql)!,
            now,
            DeletionStore.ReadNewest(connection));
    }

    private BackupManifest Describe(DateTimeOffset now)
    {
        using SqliteConnection connection = OpenCopy();
        return Describe(connection, now);
    }

    private SqliteConnection OpenCopy()
    {
        var connection = new SqliteConnection($"Data Source={CopyPath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        return connection;
    }

    /// <remarks>
    /// The key that proves who the Node is stays out of it. So someone who can open a backup still cannot pass
    /// themselves off as this Node. The recovery file contains it.
    /// </remarks>
    private BackupPart[] ListParts()
    {
        return
        [
            BackupPart.FromFile(
                NodeKeyStore.SecretsKeyName,
                Path.Combine(_dataFolder.Path, NodeKeyStore.SecretsKeyName)),
            BackupPart.FromFile(Path.GetFileName(_dataFolder.SettingsFile), _dataFolder.SettingsFile),
            BackupPart.FromFile(Path.GetFileName(_dataFolder.DatabaseFile), CopyPath),
        ];
    }

    private bool HasSpace(string folder, long fileBytes = 0)
    {
        long needed = (long)((new FileInfo(_dataFolder.DatabaseFile).Length + fileBytes) * SpaceFactor);
        return new DriveInfo(folder).AvailableFreeSpace > needed;
    }
}
