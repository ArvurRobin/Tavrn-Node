using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Looks after all live connections with one shared timer: it ends silent ones, keeps the sessions of the others alive,
/// and says goodbye when the Node stops.
/// </summary>
internal sealed class LiveConnectionCare : BackgroundService
{
    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(5);

    // Sessions only remember the day of their last use.
    private static readonly TimeSpan s_sessionCheck = TimeSpan.FromDays(1);

    private readonly LiveConnections _connections;
    private readonly Sessions _sessions;
    private readonly TimeProvider _time;
    private readonly CancellationTokenRegistration _stopping;

    public LiveConnectionCare(
        LiveConnections connections,
        Sessions sessions,
        TimeProvider time,
        IHostApplicationLifetime lifetime)
    {
        _connections = connections;
        _sessions = sessions;
        _time = time;

        // Comes before the web server stops. It waits for open connections, so these must know that they should end.
        _stopping = lifetime.ApplicationStopping.Register(connections.Close);
    }

    public override void Dispose()
    {
        _stopping.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_pause, _time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CheckAsync(stoppingToken);
        }
    }

    /// <summary>Looks at every connection once.</summary>
    internal async Task CheckAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach (LiveConnection connection in _connections.ListAll())
        {
            connection.CheckSilence();
            if (now - connection.SessionCheckedAt >= s_sessionCheck)
            {
                await RenewSessionAsync(connection, now, cancellationToken);
            }
        }
    }

    private async Task RenewSessionAsync(
        LiveConnection connection,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            connection.SessionCheckedAt = now;
            if (!await _sessions.RenewAsync(connection.Session, cancellationToken))
            {
                connection.SayGoodbye(GoodbyeReason.SessionEnded);
            }
        }
        catch (SqliteException)
        {
            // For example a full disk. A session lasts 90 days without use, so the next day is early enough.
        }
    }
}
