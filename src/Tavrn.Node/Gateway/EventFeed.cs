using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Passes new events on to the live connections. It reads them from the event log in the order of their numbers,
/// instead of being told about them by whoever made a change. So a connection always gets them in order, and none can
/// be forgotten.
/// </summary>
internal sealed class EventFeed : BackgroundService
{
    private const int MostAtOnce = 256;

    private static readonly TimeSpan s_pauseAfterError = TimeSpan.FromSeconds(1);

    private readonly Database _database;
    private readonly LiveConnections _connections;
    private readonly ILogger<EventFeed> _logger;

    // Holds one place at most: it does not matter how often something was saved since the last look.
    private readonly SemaphoreSlim _somethingSaved = new(0);

    private long _lastEventId;

    public EventFeed(Database database, LiveConnections connections, ILogger<EventFeed> logger)
    {
        _database = database;
        _connections = connections;
        _logger = logger;
    }

    /// <summary>Names the list of events, see <see cref="EventLogId"/>.</summary>
    public ByteString LogId { get; private set; } = ByteString.Empty;

    /// <summary>Must run before the first connection arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        LogId = await _database.WriteAsync(EventLogId.ReadOrCreate, cancellationToken);
        _lastEventId = await _database.ReadAsync(EventLog.ReadNewest, cancellationToken);

        // Apps that connect now catch up on everything before this themselves.
        _connections.HandOut([], _lastEventId);
        _database.Saved += Wake;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            await _somethingSaved.WaitAsync(stoppingToken);
            try
            {
                while (await PassOnAsync(stoppingToken))
                {
                }
            }
            catch (SqliteException error)
            {
                // Nothing is lost, because the next try begins at the same number.
                NodeLog.EventsUnreadable(_logger, error);
                await Task.Delay(s_pauseAfterError, stoppingToken);
                Wake();
            }
        }
    }

    public override void Dispose()
    {
        _database.Saved -= Wake;
        _somethingSaved.Dispose();
        base.Dispose();
    }

    private void Wake()
    {
        // Two threads can get here at once. One place too many only causes one look too many.
        if (_somethingSaved.CurrentCount == 0)
        {
            _somethingSaved.Release();
        }
    }

    /// <summary>Passes on the next events.</summary>
    /// <returns>True if there may be more.</returns>
    private async Task<bool> PassOnAsync(CancellationToken cancellationToken)
    {
        (List<StoredEvent> events, List<(AccountId Account, byte[] Message)> messages) = await _database.ReadAsync(
            connection => ReadNext(connection, _lastEventId),
            cancellationToken);
        if (events.Count == 0)
        {
            return false;
        }

        _lastEventId = events[^1].Id;
        _connections.HandOut(messages, _lastEventId);
        await EndLostSessionsAsync(events, cancellationToken);
        return events.Count == MostAtOnce;
    }

    private static (List<StoredEvent> Events, List<(AccountId Account, byte[] Message)> Messages) ReadNext(
        SqliteConnection connection,
        long after)
    {
        List<StoredEvent> events = EventLog.ReadNext(connection, after, MostAtOnce);
        var messages = new List<(AccountId Account, byte[] Message)>(events.Count);
        foreach (StoredEvent stored in events)
        {
            // Created once, however many devices get it.
            if (EventMessages.Create(connection, stored) is byte[] message)
            {
                messages.Add((stored.Account, message));
            }
        }

        return (events, messages);
    }

    /// <summary>Ends the live connections of devices that were logged out.</summary>
    private async Task EndLostSessionsAsync(List<StoredEvent> events, CancellationToken cancellationToken)
    {
        foreach (StoredEvent stored in events)
        {
            LiveConnection[] connections = stored.Kind == EventKind.SessionsChanged
                ? _connections.List(stored.Account)
                : [];
            if (connections.Length == 0)
            {
                continue;
            }

            LiveConnection[] lost = await _database.ReadAsync(
                connection => Array.FindAll(connections, one => !SessionStore.Exists(connection, one.Session.Id)),
                cancellationToken);
            foreach (LiveConnection connection in lost)
            {
                connection.SayGoodbye(GoodbyeReason.SessionEnded);
            }
        }
    }
}
