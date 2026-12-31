using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>Deletes expired invitations once a day, because a username in one can be personal data.</summary>
internal sealed class ExpiredInviteCleaner : BackgroundService
{
    private static readonly TimeSpan s_pause = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly TimeProvider _time;

    public ExpiredInviteCleaner(Database database, TimeProvider time)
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
                // For example a full disk. Expired invitations are never accepted, so the next day is early enough.
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private int RemoveExpired(SqliteConnection connection)
    {
        return NodeInviteStore.RemoveExpired(connection, _time.GetUtcNow().ToUnixTimeMilliseconds());
    }
}
