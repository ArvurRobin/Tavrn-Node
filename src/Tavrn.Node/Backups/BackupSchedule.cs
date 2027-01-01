using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Mail;
using Tavrn.Node.Setup;

namespace Tavrn.Node.Backups;

/// <summary>Makes the nightly backup, and keeps the list of deletions next to the backups up to date.</summary>
internal sealed class BackupSchedule : BackgroundService
{
    // If the disk breaks, deletions of the last seconds are forgotten together with the messages of the whole day.
    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_retryPause = TimeSpan.FromHours(1);

    private readonly Database _database;
    private readonly NodeBackups _backups;
    private readonly NodeSetup _setup;
    private readonly NodeDoor _door;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;

    public BackupSchedule(
        Database database,
        NodeBackups backups,
        NodeSetup setup,
        NodeDoor door,
        NodeMail mail,
        TimeProvider time)
    {
        _database = database;
        _backups = backups;
        _setup = setup;
        _door = door;
        _mail = mail;
        _time = time;
    }

    /// <summary>Returns the last time at which a backup should have begun.</summary>
    public static DateTimeOffset FindLastPlanned(int hour, DateTimeOffset now, TimeZoneInfo zone)
    {
        DateTime local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        DateTime planned = local.Date.AddHours(hour);
        if (planned > local)
        {
            planned = planned.AddDays(-1);
        }

        return new DateTimeOffset(planned, zone.GetUtcOffset(planned));
    }

    /// <summary>Does what is due at the moment.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        if (_setup.IsOpen)
        {
            return;
        }

        if (await IsDueAsync(cancellationToken))
        {
            bool failedBefore = await _database.ReadAsync(BackupFailure.Read, cancellationToken) is not null;
            BackupProblem problem = await _backups.CreateAsync(BackupSpeed.Nightly, cancellationToken);
            if (problem is not (BackupProblem.None or BackupProblem.AlreadyRunning) && !failedBefore)
            {
                await TellNodeAdminsAsync(problem, cancellationToken);
            }
        }

        await _backups.SaveDeletionsAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_door.IsOpen)
        {
            await _backups.SaveDeletionsAsync(CancellationToken.None);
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
            catch (SqliteException)
            {
                // For example a full disk. The next try follows soon.
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<bool> IsDueAsync(CancellationToken cancellationToken)
    {
        (BackupSettings settings, BackupFailure? failure) = await _database.ReadAsync(
            connection => (BackupSettings.Read(connection), BackupFailure.Read(connection)),
            cancellationToken);
        DateTimeOffset now = _time.GetUtcNow();
        if (!settings.IsOn || failure?.HappenedAt > (now - s_retryPause).ToUnixTimeMilliseconds())
        {
            return false;
        }

        DateTimeOffset planned = FindLastPlanned(settings.Hour, now, _time.LocalTimeZone);
        try
        {
            IReadOnlyList<StoredBackup> backups = _backups.FolderOf(settings).List();
            return backups.Count == 0 || backups[0].CreatedAt < planned;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Trying is what finds out what is wrong, and tells the Node Admins.
            return true;
        }
    }

    private async Task TellNodeAdminsAsync(BackupProblem problem, CancellationToken cancellationToken)
    {
        List<AccountOwner> nodeAdmins = await _database.ReadAsync(
            AccountCareStore.ListNodeAdmins,
            cancellationToken);
        foreach (AccountOwner nodeAdmin in nodeAdmins.Where(nodeAdmin => nodeAdmin.Email is not null))
        {
            await _mail.SendAsync(
                (nodeName, nodeAddress) => MailTexts.BackupFailed(nodeAdmin, nodeName, nodeAddress, problem),
                cancellationToken);
        }
    }
}
