using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Backups;
using Tavrn.Node.Identity;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>Lets Node Admins choose when and where backups are made, and start one.</summary>
internal sealed class BackupAdministration
{
    // One missed night can be a machine that was off.
    private static readonly TimeSpan s_overdue = TimeSpan.FromHours(48);

    private readonly Database _database;
    private readonly NodeBackups _backups;
    private readonly NodeKeys _keys;
    private readonly SecondFactor _secondFactor;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly TimeProvider _time;

    public BackupAdministration(
        Database database,
        NodeBackups backups,
        NodeKeys keys,
        SecondFactor secondFactor,
        IHostApplicationLifetime lifetime,
        TimeProvider time)
    {
        _database = database;
        _backups = backups;
        _keys = keys;
        _secondFactor = secondFactor;
        _lifetime = lifetime;
        _time = time;
    }

    public async Task<BackupState> ReadAsync(CancellationToken cancellationToken)
    {
        (BackupSettings settings, BackupFailure? failure) = await _database.ReadAsync(
            connection => (BackupSettings.Read(connection), BackupFailure.Read(connection)),
            cancellationToken);
        BackupFolder folder = _backups.FolderOf(settings);
        IReadOnlyList<StoredBackup> backups = [];
        try
        {
            backups = folder.List();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failure ??= new BackupFailure(_time.GetUtcNow().ToUnixTimeMilliseconds(), BackupProblem.FolderUnusable);
        }

        return new BackupState(
            settings,
            folder.Path,
            [.. backups.Select(one => new ListedBackup(one.CreatedAt.ToUnixTimeMilliseconds(), one.SizeBytes))],
            _backups.IsRunning,
            settings.IsOn && backups.Count > 0 && backups[0].CreatedAt < _time.GetUtcNow() - s_overdue,
            failure);
    }

    public async Task<AdministrationProblem> SaveAsync(
        Session nodeAdmin,
        SaveBackupRequest request,
        CancellationToken cancellationToken)
    {
        BackupSettings settings = request.Settings with { Folder = request.Settings.Folder.Trim() };
        if (!settings.IsAllowed())
        {
            return new AdministrationProblem(AdministrationError.InvalidBackupSettings);
        }

        // Only tried out together with a valid code, because it creates a folder on the machine.
        bool isUsable = true;
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            nodeAdmin.Account,
            request.Code,
            connection =>
            {
                isUsable = CanWrite(_backups.FolderOf(settings).Path);
                if (isUsable)
                {
                    settings.Write(connection);
                    BackupFailure.Forget(connection);
                    Log(connection, LoggedAction.NodeSettingsChanged, nodeAdmin, "backups");
                }
            },
            cancellationToken);
        return confirmation.IsConfirmed && !isUsable
            ? new AdministrationProblem(AdministrationError.BackupFolderUnusable)
            : AdministrationProblem.From(confirmation);
    }

    /// <summary>Starts a backup, which goes on after the answer. The page asks again how far it is.</summary>
    public async Task<AdministrationError> StartAsync(Session nodeAdmin, CancellationToken cancellationToken)
    {
        if (_backups.IsRunning)
        {
            return AdministrationError.BackupRunning;
        }

        await _database.WriteAsync(
            connection => Log(connection, LoggedAction.BackupStarted, nodeAdmin),
            cancellationToken);
        _ = CreateAsync();
        return AdministrationError.None;
    }

    /// <summary>Creates a new recovery file. The earlier ones still work, because the keys stay the same.</summary>
    public async Task<(AdministrationProblem Problem, CreatedRecoveryFile? File)> CreateRecoveryFileAsync(
        Session nodeAdmin,
        RecoveryFileRequest request,
        CancellationToken cancellationToken)
    {
        if (!PasswordRules.Allows(request.Password))
        {
            return (new AdministrationProblem(AdministrationError.InvalidRecoveryPassword), null);
        }

        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            nodeAdmin.Account,
            request.Code,
            connection => Log(connection, LoggedAction.RecoveryFileCreated, nodeAdmin),
            cancellationToken);
        if (!confirmation.IsConfirmed)
        {
            return (AdministrationProblem.From(confirmation), null);
        }

        byte[] file = _keys.CreateRecoveryFile(request.Password, _time);
        return (default, new CreatedRecoveryFile(Encoding.UTF8.GetString(file)));
    }

    private static bool CanWrite(string folder)
    {
        string probe = Path.Combine(folder, "tavrn-node-test.tmp");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(probe, [0]);
            File.Delete(probe);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task CreateAsync()
    {
        try
        {
            await _backups.CreateAsync(BackupSpeed.Asked, _lifetime.ApplicationStopping);
        }
        catch (Exception error) when (error is OperationCanceledException or SqliteException)
        {
            // The Node is being stopped, or cannot save anything. The page shows that there is no new backup.
        }
    }

    private bool Log(SqliteConnection connection, LoggedAction action, Session nodeAdmin, string subject = "")
    {
        connection.LogForNode(new ActionEntry(action, nodeAdmin.Account, Subject: subject), _time);
        return true;
    }
}
