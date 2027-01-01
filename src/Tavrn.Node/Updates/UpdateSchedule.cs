using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Mail;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Updates;

/// <summary>Looks for a new version once a day, tells the Node Admins, and installs it if they want that.</summary>
internal sealed class UpdateSchedule : BackgroundService
{
    private const string ToldKey = "update_told";

    private static readonly TimeSpan s_pause = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_checkPause = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly NodeUpdates _updates;
    private readonly NodeDoor _door;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;
    private readonly ILogger<UpdateSchedule> _logger;

    public UpdateSchedule(
        Database database,
        NodeUpdates updates,
        NodeDoor door,
        NodeMail mail,
        TimeProvider time,
        ILogger<UpdateSchedule> logger)
    {
        _database = database;
        _updates = updates;
        _door = door;
        _mail = mail;
        _time = time;
        _logger = logger;
    }

    /// <summary>Does what is due at the moment.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        UpdateSettings settings = await _database.ReadAsync(UpdateSettings.Read, cancellationToken);
        if (settings.Mode == UpdateMode.Off || !_updates.IsPossible)
        {
            return;
        }

        long latestCheck = (_time.GetUtcNow() - s_checkPause).ToUnixTimeMilliseconds();
        if (_updates.Status.CheckedAt is null || _updates.Status.CheckedAt <= latestCheck)
        {
            await _updates.CheckAsync(cancellationToken);
        }

        // A version that did not work here is only tried again when a Node Admin asks for it.
        string? version = _updates.Status.NewVersion;
        if (version is null || version == _updates.FailedVersion)
        {
            return;
        }

        if (settings.Mode == UpdateMode.Notify)
        {
            await TellOnceAsync(version, hasFailed: false, cancellationToken);
        }
        else if (TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone).Hour == settings.Hour)
        {
            await _updates.InstallAsync(cancellationToken);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _door.WhenOpenAsync(stoppingToken);
        if (_updates.FailedVersion is string failed)
        {
            NodeLog.UpdateUndone(_logger, failed);
            await TellOnceAsync(failed, hasFailed: true, stoppingToken);
        }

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

    /// <summary>Sends an email to every Node Admin who has an address, but never twice about the same.</summary>
    private async Task TellOnceAsync(string version, bool hasFailed, CancellationToken cancellationToken)
    {
        string news = (hasFailed ? "failed " : "available ") + version;
        List<AccountOwner> nodeAdmins = await _database.WriteAsync(
            connection =>
            {
                if (NodeSettingsTable.Read(connection, ToldKey) == news)
                {
                    return [];
                }

                // Before sending, because an email less is better than one every few minutes.
                NodeSettingsTable.Write(connection, ToldKey, news);
                return AccountCareStore.ListNodeAdmins(connection);
            },
            cancellationToken);
        foreach (AccountOwner nodeAdmin in nodeAdmins.Where(nodeAdmin => nodeAdmin.Email is not null))
        {
            await _mail.SendAsync(
                (nodeName, nodeAddress) => hasFailed
                    ? MailTexts.UpdateUndone(nodeAdmin, nodeName, nodeAddress, version)
                    : MailTexts.UpdateAvailable(nodeAdmin, nodeName, nodeAddress, version),
                cancellationToken);
        }
    }
}
