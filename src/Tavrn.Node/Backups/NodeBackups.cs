using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Backups;

/// <summary>Makes backups of the running Node, one at a time, and cleans up old ones.</summary>
internal sealed class NodeBackups : IDisposable
{
    private readonly Database _database;
    private readonly DataFolder _dataFolder;
    private readonly NodeKeys _keys;
    private readonly BackupMaker _maker;
    private readonly TimeProvider _time;
    private readonly ILogger<NodeBackups> _logger;
    private readonly SemaphoreSlim _turn = new(1);

    // What the copy of the list of deletions next to the backups contains.
    private (string Folder, long Oldest, long Newest)? _savedDeletions;

    public NodeBackups(
        Database database,
        DataFolder dataFolder,
        NodeKeys keys,
        TimeProvider time,
        ILogger<NodeBackups> logger)
    {
        _database = database;
        _dataFolder = dataFolder;
        _keys = keys;
        _maker = new BackupMaker(dataFolder, keys);
        _time = time;
        _logger = logger;
    }

    /// <summary>True while a backup is being made.</summary>
    public bool IsRunning => _turn.CurrentCount == 0;

    /// <summary>Returns the folder that counts with these settings.</summary>
    public BackupFolder FolderOf(BackupSettings settings)
    {
        string path = settings.Folder == "" ? Path.Combine(_dataFolder.Path, "backups") : settings.Folder;
        return new BackupFolder(path, BackupMaker.Program);
    }

    /// <summary>Makes a backup now, and remembers if that fails.</summary>
    /// <param name="share">See <see cref="BackupSpeed"/>.</param>
    /// <param name="cancellationToken">Gives up and leaves nothing behind.</param>
    public async Task<BackupProblem> CreateAsync(double share, CancellationToken cancellationToken)
    {
        if (!await _turn.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return BackupProblem.AlreadyRunning;
        }

        try
        {
            BackupSettings settings = await _database.ReadAsync(BackupSettings.Read, cancellationToken);
            BackupFolder folder = FolderOf(settings);
            long start = _time.GetTimestamp();
            var pace = new Pace(share, cancellationToken);
            BackupProblem problem = await RunOnOwnThreadAsync(() => Create(folder, pace));
            await RememberAsync(problem, cancellationToken);
            if (problem == BackupProblem.None)
            {
                long durationS = (long)_time.GetElapsedTime(start).TotalSeconds;
                NodeLog.BackupCreated(_logger, durationS);
                await CleanUpAsync(folder, settings, cancellationToken);
            }
            else
            {
                NodeLog.BackupFailed(_logger, problem);
            }

            return problem;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Brings the list of deletions next to the backups up to date, if something was deleted since the last time.
    /// </summary>
    public async Task SaveDeletionsAsync(CancellationToken cancellationToken)
    {
        BackupSettings settings = await _database.ReadAsync(BackupSettings.Read, cancellationToken);
        string folder = FolderOf(settings).Path;
        (long oldest, long newest) = await _database.ReadAsync(
            connection => (DeletionStore.ReadOldest(connection), DeletionStore.ReadNewest(connection)),
            cancellationToken);

        // Without the folder, there is no backup either.
        if (_savedDeletions == (folder, oldest, newest) || !Directory.Exists(folder))
        {
            return;
        }

        (List<Deletion> deletions, BackupManifest manifest) = await _database.ReadAsync(
            connection => (
                DeletionStore.List(connection),
                BackupMaker.Describe(connection, _time.GetUtcNow())),
            cancellationToken);
        try
        {
            DeletionFile.Write(
                folder,
                manifest,
                deletions,
                _keys.BackupKey,
                Pace.WithoutRest(cancellationToken));
            _savedDeletions = (folder, oldest, newest);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next try is soon, and the next backup tells the Node Admins if the folder stays unusable.
        }
    }

    public void Dispose()
    {
        _turn.Dispose();
    }

    /// <summary>The pauses of the work would otherwise block a thread that answers requests.</summary>
    private static Task<T> RunOnOwnThreadAsync<T>(Func<T> work)
    {
        return Task.Factory.StartNew(
            work,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private BackupProblem Create(BackupFolder folder, Pace pace)
    {
        try
        {
            return _maker.Create(folder, _time.GetUtcNow(), pace);
        }
        catch (InvalidDataException)
        {
            return BackupProblem.BackupDamaged;
        }
        catch (Exception error) when (IsDiskFull(error))
        {
            return BackupProblem.DiskFull;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
        {
            return BackupProblem.FolderUnusable;
        }
    }

    private static bool IsDiskFull(Exception error)
    {
        const int Full = 13;
        const int LinuxNoSpace = 28;
        const int WindowsDiskFull = unchecked((int)0x80070070);
        return error is SqliteException { SqliteErrorCode: Full }
            || error is IOException { HResult: LinuxNoSpace or WindowsDiskFull };
    }

    private async Task RememberAsync(BackupProblem problem, CancellationToken cancellationToken)
    {
        await _database.WriteAsync(
            connection =>
            {
                if (problem == BackupProblem.None)
                {
                    BackupFailure.Forget(connection);
                }
                else
                {
                    new BackupFailure(_time.GetUtcNow().ToUnixTimeMilliseconds(), problem).Write(connection);
                }

                return true;
            },
            cancellationToken);
    }

    /// <summary>Deletes old backups, and then the entries about deletions that none of the others needs.</summary>
    private async Task CleanUpAsync(
        BackupFolder folder,
        BackupSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<StoredBackup> backups = folder.CleanUp(settings.Retention, _time.GetUtcNow());
            long known = backups.Count == 0 ? 0 : ReadNewestDeletion(backups[^1].Path);
            long latest = (_time.GetUtcNow() - settings.LongestKept).ToUnixTimeMilliseconds();
            await _database.WriteAsync(
                connection => DeletionStore.RemoveOld(connection, known, latest),
                cancellationToken);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // The new backup is there, and the next night is early enough for the old ones.
        }

        await SaveDeletionsAsync(cancellationToken);
    }

    /// <returns>0 if the file cannot be opened, so that no entry is removed.</returns>
    private long ReadNewestDeletion(string path)
    {
        using FileStream file = File.OpenRead(path);
        using BackupReader? reader = BackupReader.TryOpen(file, [_keys.BackupKey]);
        return reader?.Manifest.NewestDeletion ?? 0;
    }
}
