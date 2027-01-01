using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Events;
using Tavrn.Node.Reports;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Deletes once a day what has expired and can contain personal data: invitations, resets, sessions, earlier
/// usernames, events, notices, log entries, and accounts that were deleted or that nobody uses.
/// </summary>
internal sealed class ExpiredEntryCleaner : BackgroundService
{
    private static readonly TimeSpan s_pause = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly InactiveAccounts _inactiveAccounts;
    private readonly NodeDoor _door;
    private readonly TimeProvider _time;

    public ExpiredEntryCleaner(Database database, InactiveAccounts inactiveAccounts, NodeDoor door, TimeProvider time)
    {
        _database = database;
        _inactiveAccounts = inactiveAccounts;
        _door = door;
        _time = time;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _door.WhenOpenAsync(stoppingToken);
        using var timer = new PeriodicTimer(s_pause, _time);
        do
        {
            try
            {
                await _database.WriteAsync(RemoveExpired, stoppingToken);
                await _inactiveAccounts.WarnAsync(stoppingToken);
            }
            catch (SqliteException)
            {
                // For example a full disk. Expired entries are never accepted, so the next day is early enough.
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private int RemoveExpired(SqliteConnection connection)
    {
        DateTimeOffset now = _time.GetUtcNow();
        long nowMs = now.ToUnixTimeMilliseconds();
        return NodeInviteStore.RemoveExpired(connection, nowMs)
            + AccountCareStore.RemoveExpiredResets(connection, nowMs)
            + SessionStore.RemoveUnusedSince(connection, Sessions.FindEarliestUse(now))
            + ReservedUsernameStore.RemoveExpired(connection, nowMs)
            + AccountArchive.Empty(connection, now)
            + InactiveAccounts.Archive(connection, now)
            + ServerCleaner.RemoveOld(connection, now)
            + Notices.RemoveOld(connection, now)
            + EventLog.RemoveOld(connection, now)
            + HandledActions.RemoveOld(connection, now);
    }
}
