using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Connections;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Web;

/// <summary>Limits how many connections one IP address can hold at once. Node Admins can change the number.</summary>
internal sealed class ConnectionRule
{
    /// <summary>Enough for a family or a small office, and far below what the Node can hold in total.</summary>
    public const int DefaultMost = 50;

    // A single browser already opens about six connections at once.
    private const int LowestMost = 10;
    private const int HighestMost = 1000;

    private readonly Database _database;
    private readonly ConnectionLimit _limit = new(DefaultMost);

    public ConnectionRule(Database database)
    {
        _database = database;
    }

    public int MostPerAddress => _limit.MostPerAddress;

    public static bool IsAllowed(int mostPerAddress)
    {
        return mostPerAddress is >= LowestMost and <= HighestMost;
    }

    /// <summary>Must run before the first connection arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        string? stored = await _database.ReadAsync(
            connection => NodeSettingsTable.Read(connection, NodeSettingsTable.ConnectionsPerAddress),
            cancellationToken);
        _limit.MostPerAddress = stored is null ? DefaultMost : int.Parse(stored, CultureInfo.InvariantCulture);
    }

    /// <param name="mostPerAddress">Must be allowed, see <see cref="IsAllowed"/>.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task SaveAsync(
        int mostPerAddress,
        CancellationToken cancellationToken,
        Action<SqliteConnection>? alongside = null)
    {
        string value = mostPerAddress.ToString(CultureInfo.InvariantCulture);
        await _database.WriteAsync(
            connection =>
            {
                alongside?.Invoke(connection);
                return NodeSettingsTable.Write(connection, NodeSettingsTable.ConnectionsPerAddress, value);
            },
            cancellationToken);
        _limit.MostPerAddress = mostPerAddress;
    }

    /// <summary>Runs for each new connection, before the Node reads anything from it.</summary>
    public async Task RunAsync(ConnectionContext connection, ConnectionDelegate next)
    {
        IPAddress address = (connection.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
        if (!_limit.TryEnter(address))
        {
            // Without an answer, because writing one would be work that an attacker causes.
            connection.Abort();
            return;
        }

        try
        {
            await next(connection);
        }
        finally
        {
            _limit.Leave(address);
        }
    }
}
