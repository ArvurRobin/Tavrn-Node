using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Files;

/// <summary>
/// Deletes files from the disk soon after the last message, item or upload that used them is gone. Once a day, it also
/// looks for files that nothing knows, for example after a power cut.
/// </summary>
internal sealed class FileCleaner : BackgroundService
{
    /// <summary>How long an upload waits to be used.</summary>
    public static readonly TimeSpan UploadLifetime = TimeSpan.FromHours(24);

    // Everyone who writes has to wait for a step.
    private const int MostAtOnce = 20;

    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_searchPause = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly ContentFolder _folder;
    private readonly RunningUploads _running;
    private readonly NodeDoor _door;
    private readonly TimeProvider _time;
    private readonly ILogger<FileCleaner> _logger;
    private DateTimeOffset _nextSearch;

    public FileCleaner(
        Database database,
        ContentFolder folder,
        RunningUploads running,
        NodeDoor door,
        TimeProvider time,
        ILogger<FileCleaner> logger)
    {
        _database = database;
        _folder = folder;
        _running = running;
        _door = door;
        _time = time;
        _logger = logger;
    }

    /// <summary>Deletes everything that has to go at the moment.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        long latest = (_time.GetUtcNow() - UploadLifetime).ToUnixTimeMilliseconds();
        if (await _database.ReadAsync(connection => UploadStore.HasOld(connection, latest), cancellationToken))
        {
            await _database.WriteAsync(connection => UploadStore.RemoveOld(connection, latest), cancellationToken);
        }

        while (await _database.ReadAsync(HasUnused, cancellationToken))
        {
            await _database.WriteAsync(RemoveUnused, cancellationToken);
        }

        await RemoveStrayUploadsAsync(cancellationToken);
        if (_time.GetUtcNow() >= _nextSearch)
        {
            await RemoveUnknownAsync(cancellationToken);
            _nextSearch = _time.GetUtcNow() + s_searchPause;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _door.WhenOpenAsync(stoppingToken);
        using var timer = new PeriodicTimer(s_pause, _time);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
            {
                // What is left is found again the next time.
                NodeLog.FilesNotRemoved(_logger, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static bool HasUnused(SqliteConnection connection)
    {
        return FileStore.ListUnused(connection, most: 1).Count > 0;
    }

    /// <summary>
    /// The file goes before its entry. If the power fails in between, the entry leads back to it. Nobody can begin to
    /// use the same content meanwhile, because that needs a change as well.
    /// </summary>
    private bool RemoveUnused(SqliteConnection connection)
    {
        foreach (StoredFile file in FileStore.ListUnused(connection, MostAtOnce))
        {
            string path = _folder.PathOf(file.Hash);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            FileStore.Remove(connection, file.Number);
        }

        return true;
    }

    /// <summary>Removes what has arrived of uploads that were cancelled or given up.</summary>
    private async Task RemoveStrayUploadsAsync(CancellationToken cancellationToken)
    {
        foreach ((long upload, string path) in _folder.ListUploads())
        {
            bool isWaiting = _running.IsRunning(upload)
                || await _database.ReadAsync(
                    connection => UploadStore.IsWaiting(connection, upload),
                    cancellationToken);
            if (!isWaiting)
            {
                File.Delete(path);
            }
        }
    }

    private async Task RemoveUnknownAsync(CancellationToken cancellationToken)
    {
        foreach ((byte[] hash, string path) in _folder.ListContents())
        {
            if (await _database.ReadAsync(connection => FileStore.IsKnown(connection, hash), cancellationToken))
            {
                continue;
            }

            // Looked up again within a change, because someone could be uploading it just now.
            await _database.WriteAsync(
                connection =>
                {
                    bool isUnknown = !FileStore.IsKnown(connection, hash);
                    if (isUnknown)
                    {
                        File.Delete(path);
                    }

                    return isUnknown;
                },
                cancellationToken);
        }
    }
}
