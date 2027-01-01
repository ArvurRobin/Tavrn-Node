using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Storage;
using Tavrn.Hosting.Updates;
using Tavrn.Node.Backups;

namespace Tavrn.Node.Updates;

/// <summary>
/// Looks for a new version, downloads it and prepares it. The <see cref="Starter"/> then starts it, and returns to the
/// old one if it does not work.
/// </summary>
internal sealed class NodeUpdates : IDisposable
{
    private readonly ReleaseSource? _source;
    private readonly Version _ownVersion;
    private readonly DataFolder _dataFolder;
    private readonly UpdateFiles _files;
    private readonly InstalledPrograms _programs;
    private readonly NodeBackups _backups;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly TimeProvider _time;
    private readonly ILogger<NodeUpdates> _logger;
    private readonly SemaphoreSlim _turn = new(1);
    private volatile Release? _found;
    private volatile UpdateStatus _status = new(null, null, null, UpdateProblem.None, IsInstalling: false);

    /// <param name="options">Where to look, and whom to trust.</param>
    /// <param name="dataFolder">Where new versions are stored.</param>
    /// <param name="backups">Makes the backup before each update.</param>
    /// <param name="lifetime">Ends the program, so that the new version can start.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The technical log.</param>
    public NodeUpdates(
        UpdateOptions options,
        DataFolder dataFolder,
        NodeBackups backups,
        IHostApplicationLifetime lifetime,
        TimeProvider time,
        ILogger<NodeUpdates> logger)
    {
        _source = options.IsPossible ? new ReleaseSource(options.Address!, options.Trust) : null;
        _ownVersion = options.OwnVersion;
        _dataFolder = dataFolder;
        _files = new UpdateFiles(dataFolder);
        _programs = new InstalledPrograms(_files.ProgramFolder, options.Trust);
        _backups = backups;
        _lifetime = lifetime;
        _time = time;
        _logger = logger;
    }

    /// <summary>False if this program trusts no key, has no address, or was not started by a starter.</summary>
    public bool IsPossible => _source is not null;

    public UpdateStatus Status => _status;

    /// <summary>The version that should run after this one has ended. Nothing if it ends for another reason.</summary>
    public Version? Prepared { get; private set; }

    /// <summary>The last version that did not work here.</summary>
    public string? FailedVersion => _files.Load().Failed;

    private string DownloadPath => Path.Combine(_dataFolder.Path, "update-download.tmp");

    /// <summary>Asks for the newest version.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (_source is null)
        {
            return;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            (Release? release, ReleaseProblem problem) = await _source.FindNewestAsync(cancellationToken);
            _found = release?.Version > _ownVersion ? release : null;
            _status = new UpdateStatus(
                _found?.Version.ToString(),
                _found?.PublishedAt.ToUnixTimeMilliseconds(),
                _time.GetUtcNow().ToUnixTimeMilliseconds(),
                UpdateProblems.From(problem),
                IsInstalling: false);
            if (problem != ReleaseProblem.None)
            {
                NodeLog.UpdateCheckFailed(_logger, _status.Problem);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Installs the version that was found last, and ends the program if that worked.</summary>
    public async Task InstallAsync(CancellationToken cancellationToken)
    {
        // A second click must not start a second installation.
        if (_source is null || !await _turn.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return;
        }

        try
        {
            if (_found is not Release release || Prepared is not null)
            {
                return;
            }

            _status = _status with { IsInstalling = true, Problem = UpdateProblem.None };
            UpdateProblem problem = await PrepareAsync(_source, release, cancellationToken);
            _status = _status with { IsInstalling = problem == UpdateProblem.None, Problem = problem };
            if (problem == UpdateProblem.None)
            {
                NodeLog.UpdateStarting(_logger, release.Version);
                Prepared = release.Version;
                _lifetime.StopApplication();
            }
            else
            {
                NodeLog.UpdateNotInstalled(_logger, release.Version, problem);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose()
    {
        _source?.Dispose();
        _turn.Dispose();
    }

    private async Task<UpdateProblem> PrepareAsync(
        ReleaseSource source,
        Release release,
        CancellationToken cancellationToken)
    {
        try
        {
            ReleaseProblem problem = await source.DownloadAsync(release.Package, DownloadPath, cancellationToken);
            if (problem != ReleaseProblem.None)
            {
                return UpdateProblems.From(problem);
            }

            await Task.Run(() => _programs.Install(release, DownloadPath), cancellationToken);
            return await _backups.CreateAsync(BackupSpeed.Asked, cancellationToken) == BackupProblem.None
                ? UpdateProblem.None
                : UpdateProblem.NoBackup;
        }
        catch (InvalidDataException)
        {
            return UpdateProblem.DamagedDownload;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return UpdateProblem.CannotSave;
        }
        finally
        {
            File.Delete(DownloadPath);
        }
    }
}
