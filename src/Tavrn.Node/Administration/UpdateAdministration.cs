using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Updates;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>Lets Node Admins look for a new version, install it, and choose what happens by itself.</summary>
internal sealed class UpdateAdministration
{
    private readonly Database _database;
    private readonly NodeUpdates _updates;
    private readonly SecondFactor _secondFactor;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly TimeProvider _time;

    public UpdateAdministration(
        Database database,
        NodeUpdates updates,
        SecondFactor secondFactor,
        IHostApplicationLifetime lifetime,
        TimeProvider time)
    {
        _database = database;
        _updates = updates;
        _secondFactor = secondFactor;
        _lifetime = lifetime;
        _time = time;
    }

    public async Task<UpdateState> ReadAsync(CancellationToken cancellationToken)
    {
        return new UpdateState(
            await _database.ReadAsync(UpdateSettings.Read, cancellationToken),
            NodeReleases.OwnVersion.ToString(),
            _updates.IsPossible,
            _updates.Status,
            _updates.FailedVersion);
    }

    public async Task<AdministrationError> SaveAsync(
        Session nodeAdmin,
        UpdateSettings settings,
        CancellationToken cancellationToken)
    {
        if (!settings.IsAllowed())
        {
            return AdministrationError.InvalidUpdateSettings;
        }

        await _database.WriteAsync(
            connection =>
            {
                settings.Write(connection);
                Log(connection, LoggedAction.NodeSettingsChanged, nodeAdmin, "updates");
                return true;
            },
            cancellationToken);
        return AdministrationError.None;
    }

    /// <summary>Asks for the newest version now, and returns what is known then.</summary>
    public async Task<UpdateState> CheckAsync(CancellationToken cancellationToken)
    {
        await _updates.CheckAsync(cancellationToken);
        return await ReadAsync(cancellationToken);
    }

    /// <summary>Starts the installation, which goes on after the answer and ends with a restart of the Node.</summary>
    public async Task<AdministrationProblem> InstallAsync(
        Session nodeAdmin,
        InstallUpdateRequest request,
        CancellationToken cancellationToken)
    {
        // Nobody should install something else than the page has shown.
        if (_updates.Status.NewVersion is not string version || version != request.Version)
        {
            return new AdministrationProblem(AdministrationError.NoUpdate);
        }

        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            nodeAdmin.Account,
            request.Code,
            connection => Log(connection, LoggedAction.UpdateStarted, nodeAdmin, version),
            cancellationToken);
        if (confirmation.IsConfirmed)
        {
            _ = InstallAsync();
        }

        return AdministrationProblem.From(confirmation);
    }

    private async Task InstallAsync()
    {
        try
        {
            await _updates.InstallAsync(_lifetime.ApplicationStopping);
        }
        catch (Exception error) when (error is OperationCanceledException or SqliteException)
        {
            // The Node is being stopped, or cannot save anything. The old version stays.
        }
    }

    private void Log(SqliteConnection connection, LoggedAction action, Session nodeAdmin, string subject)
    {
        connection.LogForNode(new ActionEntry(action, nodeAdmin.Account, Subject: subject), _time);
    }
}
