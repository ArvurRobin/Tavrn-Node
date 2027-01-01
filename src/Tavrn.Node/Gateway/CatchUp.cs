using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Node.Storage;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Brings an app up to date when it connects: the hello of the Node, and the events the app has missed.
/// </summary>
internal sealed class CatchUp
{
    private const int MostAtOnce = 256;

    private readonly Database _database;
    private readonly EventFeed _feed;
    private readonly EventMessages _messages;
    private readonly Permissions _permissions;

    public CatchUp(Database database, EventFeed feed, EventMessages messages, Permissions permissions)
    {
        _database = database;
        _feed = feed;
        _messages = messages;
        _permissions = permissions;
    }

    /// <summary>Sends the hello and all missed events.</summary>
    /// <param name="connection">Must already follow events, so that nothing is lost between the two.</param>
    /// <param name="seen">What the app has seen, or nothing.</param>
    /// <param name="last">The last event that the connection does not get by following.</param>
    /// <param name="cancellationToken">Ends when the connection is lost.</param>
    /// <returns>False if the device was logged out in the meantime. Nothing is sent then.</returns>
    public async Task<bool> TryRunAsync(
        LiveConnection connection,
        SeenEvents? seen,
        long last,
        CancellationToken cancellationToken)
    {
        NodeHello? hello = await _database.ReadAsync(
            database => CreateHello(database, connection.Session, seen, last),
            cancellationToken);
        if (hello is null)
        {
            return false;
        }

        await connection.SendNowAsync(new NodeMessage { Hello = hello }.ToByteArray(), cancellationToken);
        if (hello.IsResumed)
        {
            await SendMissedAsync(connection, (long)seen!.LastEventId, last, cancellationToken);
        }

        return true;
    }

    private NodeHello? CreateHello(SqliteConnection database, Session session, SeenEvents? seen, long last)
    {
        // Read again, because the device may have been logged out since its key was checked. A later logout reaches the
        // connection as an event.
        AccountIdentity? account = SessionStore.Exists(database, session.Id)
            ? AccountStore.FindIdentity(database, session.Account)
            : null;
        if (account is null)
        {
            return null;
        }

        return new NodeHello
        {
            ProtocolVersion = ProtocolVersion.Current,
            OldestProtocolVersion = ProtocolVersion.OldestSupported,
            NodeName = NodeSettingsTable.ReadDisplayName(database),
            Account = EventMessages.Describe(account),
            LogId = _feed.LogId,
            LastEventId = (ulong)last,
            IsResumed = seen is not null && CanContinue(database, seen, last),
            SecondsBetweenSignsOfLife = (uint)LiveConnection.PauseBetweenSignsOfLife.TotalSeconds,
            Servers = { ServerMessages.DescribeAllJoined(database, _permissions, session.Account) },
        };
    }

    private bool CanContinue(SqliteConnection database, SeenEvents seen, long last)
    {
        return seen.LogId == _feed.LogId
            && seen.LastEventId <= (ulong)last
            && EventLog.ReachesBackTo(database, (long)seen.LastEventId);
    }

    private async Task SendMissedAsync(
        LiveConnection connection,
        long seen,
        long last,
        CancellationToken cancellationToken)
    {
        AccountId account = connection.Session.Account;
        var audience = new HashSet<AccountId> { account };
        while (true)
        {
            (List<StoredEvent> missed, List<(AccountId Account, byte[] Message)> messages) =
                await _database.ReadAsync(
                    database =>
                    {
                        List<StoredEvent> next = EventLog.ReadMissed(database, account, seen, last, MostAtOnce);
                        return (next, _messages.Create(database, next, audience));
                    },
                    cancellationToken);

            foreach ((_, byte[] message) in messages)
            {
                await connection.SendNowAsync(message, cancellationToken);
            }

            if (missed.Count < MostAtOnce)
            {
                // Moves the app past the events of others.
                await connection.SendNowAsync(LiveConnections.CreateSignOfLife(last), cancellationToken);
                return;
            }

            seen = missed[^1].Id;
        }
    }
}
