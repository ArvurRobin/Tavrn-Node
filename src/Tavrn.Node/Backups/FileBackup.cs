using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Node.Files;

namespace Tavrn.Node.Backups;

/// <summary>
/// Brings the encrypted copies of all uploaded files beside the backups up to date. Most of them are already there from
/// the backup before.
/// </summary>
internal sealed class FileBackup
{
    private const int FilesPerRead = 1000;

    private readonly ContentFolder _folder;
    private readonly BackupFileStore _copies;
    private readonly List<StoredFile> _missing = [];

    /// <param name="folder">The files of the Node.</param>
    /// <param name="copies">The copies beside the backups.</param>
    public FileBackup(ContentFolder folder, BackupFileStore copies)
    {
        _folder = folder;
        _copies = copies;
    }

    /// <summary>The files that are damaged or gone, and of which there is no older copy either.</summary>
    public List<byte[]> Lost { get; } = [];

    /// <summary>Lists every file that the database knows, and that something uses.</summary>
    public static IEnumerable<StoredFile> ListAll(SqliteConnection connection)
    {
        long last = 0;
        while (FileStore.List(connection, last, FilesPerRead) is { Count: > 0 } files)
        {
            foreach (StoredFile file in files)
            {
                yield return file;
            }

            last = files[^1].Number;
        }
    }

    /// <summary>Finds out which files have no copy yet.</summary>
    /// <param name="connection">The database as the backup contains it.</param>
    /// <param name="pace">How fast to work.</param>
    /// <returns>How many bytes they need.</returns>
    public long FindMissing(SqliteConnection connection, Pace pace)
    {
        foreach (StoredFile file in ListAll(connection))
        {
            pace.Continue();
            if (!_copies.Keep(file.Hash))
            {
                _missing.Add(file);
            }
        }

        return _missing.Sum(file => file.Size);
    }

    /// <summary>Copies the missing files.</summary>
    /// <exception cref="IOException">A copy cannot be written.</exception>
    public void AddMissing(Pace pace)
    {
        foreach (StoredFile file in _missing)
        {
            if (!_copies.TryAdd(file.Hash, _folder.PathOf(file.Hash), pace))
            {
                Lost.Add(file.Hash);
            }
        }
    }

    /// <summary>Deletes the copies that only backups needed which are gone.</summary>
    /// <param name="newest">The time of the backup that was just made.</param>
    /// <param name="oldest">The time of the oldest backup that is left.</param>
    /// <exception cref="IOException">A copy cannot be deleted.</exception>
    public void CleanUp(DateTimeOffset newest, DateTimeOffset oldest)
    {
        _copies.CleanUp(newest, oldest);
    }
}
