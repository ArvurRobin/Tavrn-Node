using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Gateway;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Presence;

/// <summary>
/// Tells people on the same Servers who has come online or gone offline. It waits a few seconds after each change and
/// then reports all at once. So a phone that changes its network does not flicker, and a start of the Node, after which
/// everyone connects again, does not cause a flood of signals.
/// </summary>
internal sealed class PresenceFeed : BackgroundService
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(3);

    private readonly Database _database;
    private readonly LiveConnections _connections;
    private readonly OnlineStatus _status;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    // Holds one place at most: it does not matter how much has changed since the last look.
    private readonly SemaphoreSlim _somethingChanged = new(0);

    public PresenceFeed(
        Database database,
        LiveConnections connections,
        OnlineStatus status,
        Permissions permissions,
        TimeProvider time)
    {
        _database = database;
        _connections = connections;
        _status = status;
        _permissions = permissions;
        _time = time;
        _connections.AccountsChanged += Wake;
    }

    /// <summary>Hides or shows the online status of an account.</summary>
    public async Task HideAsync(AccountId account, bool isHidden, CancellationToken cancellationToken)
    {
        bool hasChanged = await _database.WriteAsync(
            connection =>
            {
                if (!PresenceStore.Hide(connection, account, isHidden))
                {
                    return false;
                }

                EventLog.Add(connection, EventKind.AccountChanged, account);
                return true;
            },
            cancellationToken);
        if (hasChanged)
        {
            Wake();
        }
    }

    /// <summary>Compares who is connected with what others have been told, and reports the difference.</summary>
    public async Task ReportAsync(CancellationToken cancellationToken)
    {
        IReadOnlySet<AccountId> connected = _connections.ListAccounts();
        (HashSet<AccountId> visible, List<(byte[] Signal, List<AccountId> Recipients)> reports) =
            await _database.ReadAsync(
                connection =>
                {
                    HashSet<AccountId> shown = PresenceStore.FindVisible(connection, connected);
                    (List<AccountId> online, List<AccountId> offline) = _status.Compare(shown);
                    return (shown, CreateReports(connection, connected, online, offline));
                },
                cancellationToken);
        _status.Set(visible);
        foreach ((byte[] signal, List<AccountId> recipients) in reports)
        {
            _connections.Send(recipients, signal);
        }
    }

    public override void Dispose()
    {
        _connections.AccountsChanged -= Wake;
        _somethingChanged.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            await _somethingChanged.WaitAsync(stoppingToken);
            await Task.Delay(s_wait, _time, stoppingToken);
            try
            {
                await ReportAsync(stoppingToken);
            }
            catch (SqliteException)
            {
                // Nobody has been told anything yet, so the next change also brings what was missed now.
            }
        }
    }

    /// <summary>
    /// Creates one signal for each Server with changes. Someone who shares several Servers with an account hears of it
    /// several times, which does no harm.
    /// </summary>
    private List<(byte[] Signal, List<AccountId> Recipients)> CreateReports(
        SqliteConnection connection,
        IReadOnlySet<AccountId> connected,
        List<AccountId> online,
        List<AccountId> offline)
    {
        var changes = new Dictionary<ServerNumber, PresenceChanged>();
        foreach (AccountId account in online)
        {
            FindChanges(connection, changes, account).ForEach(one => one.OnlineIds.Add((ulong)account.Value));
        }

        foreach (AccountId account in offline)
        {
            FindChanges(connection, changes, account).ForEach(one => one.OfflineIds.Add((ulong)account.Value));
        }

        var reports = new List<(byte[] Signal, List<AccountId> Recipients)>(changes.Count);
        foreach ((ServerNumber server, PresenceChanged change) in changes)
        {
            byte[] signal = new NodeMessage { Signal = new NodeSignal { PresenceChanged = change } }.ToByteArray();
            reports.Add((signal, [.. _permissions.ListMembers(connection, server).Where(connected.Contains)]));
        }

        return reports;
    }

    private static List<PresenceChanged> FindChanges(
        SqliteConnection connection,
        Dictionary<ServerNumber, PresenceChanged> changes,
        AccountId account)
    {
        var found = new List<PresenceChanged>();
        foreach (ServerNumber server in MemberStore.ListServers(connection, account))
        {
            if (!changes.TryGetValue(server, out PresenceChanged? change))
            {
                change = new PresenceChanged();
                changes.Add(server, change);
            }

            found.Add(change);
        }

        return found;
    }

    private void Wake()
    {
        // Two threads can get here at once. One place too many only causes one look too many.
        if (_somethingChanged.CurrentCount == 0)
        {
            _somethingChanged.Release();
        }
    }
}
