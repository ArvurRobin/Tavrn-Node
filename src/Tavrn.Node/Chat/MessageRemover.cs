using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Chat;

/// <summary>
/// Deletes large numbers of messages and titles in small steps, so that everyone else can write in between: those of
/// deleted channels, threads and Servers, and those of people who have left and want that.
/// </summary>
internal sealed class MessageRemover : BackgroundService
{
    // Each message takes about half a millisecond, most of it for the search. Everyone who writes has to wait for it.
    private const int MostAtOnce = 20;

    // After each step, it rests this many times as long. So even years of messages take a fifth of a processor at most.
    private const int RestFactor = 4;

    // One source of its own, which has its turn like each Server.
    private const long Source = -1;

    // Nobody sees the messages meanwhile, apart from those of someone who has left a Server.
    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(10);

    private readonly Database _database;
    private readonly NodeDoor _door;
    private readonly TimeProvider _time;

    public MessageRemover(Database database, NodeDoor door, TimeProvider time)
    {
        _database = database;
        _door = door;
        _time = time;
    }

    /// <summary>Deletes everything that has to go at the moment.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        while (await _database.ReadAsync(HasWork, cancellationToken))
        {
            long start = _time.GetTimestamp();
            await _database.WriteAsync(Source, RunStep, cancellationToken);
            await Task.Delay(_time.GetElapsedTime(start) * RestFactor, _time, cancellationToken);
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
                // For example a full disk. What is left is still in the list.
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private bool HasWork(SqliteConnection connection)
    {
        return RemovalStore.FindNext(connection) is not null
            || RemovalStore.HasRemovedTitles(connection)
            || FindExpiredServer(connection) is not null;
    }

    private bool RunStep(SqliteConnection connection)
    {
        if (RemovalStore.FindNext(connection) is RemovalRow removal)
        {
            RunStep(connection, removal);
        }
        else if (RemovalStore.HasRemovedTitles(connection))
        {
            RemovalStore.ForgetTitles(connection, MostAtOnce);
        }
        else if (FindExpiredServer(connection) is ServerNumber server
            && RemovalStore.RemoveServer(connection, server, MostAtOnce) < MostAtOnce)
        {
            // Without its messages, the rest of a Server is small enough for one step.
            ServerStore.Remove(connection, server);
        }

        return true;
    }

    private static void RunStep(SqliteConnection connection, RemovalRow removal)
    {
        int removed = removal.Author is null
            ? RemovalStore.RemovePlace(connection, removal, MostAtOnce)
            : RemovalStore.ClearAuthor(connection, removal, MostAtOnce);
        if (removed == MostAtOnce)
        {
            return;
        }

        if (removal.Author is AccountId titled
            && PostStore.ClearTitles(connection, titled, removal.Server, removal.LastMessage, MostAtOnce) == MostAtOnce)
        {
            return;
        }

        RemovalStore.Finish(connection, removal);
        if (removal.Author is AccountId author)
        {
            RemovalStore.ForgetMarks(connection, removal);
            if (removal.Server is ServerNumber server)
            {
                EventLog.AddForServer(connection, EventKind.MessagesOfAccountChanged, server, author.Value);
            }
        }
    }

    private ServerNumber? FindExpiredServer(SqliteConnection connection)
    {
        long latest = (_time.GetUtcNow() - ServerMessages.ArchiveTime).ToUnixTimeMilliseconds();
        return ServerStore.FindExpired(connection, latest);
    }
}
