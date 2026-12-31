using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>Deletes expired invitations, resets and sessions once a day, as they can contain personal data.</summary>
internal sealed class ExpiredEntryCleaner : BackgroundService
{
    private static readonly TimeSpan s_pause = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly TimeProvider _time;

    public ExpiredEntryCleaner(Database database, TimeProvider time)
    {
        _database = database;
        _time = time;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_pause, _time);
        do
        {
            try
            {
                await _database.WriteAsync(RemoveExpired, stoppingToken);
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
        return NodeInviteStore.RemoveExpired(connection, now.ToUnixTimeMilliseconds())
            + AccountCareStore.RemoveExpiredResets(connection, now.ToUnixTimeMilliseconds())
            + SessionStore.RemoveUnusedSince(connection, Sessions.FindEarliestUse(now));
    }
}
