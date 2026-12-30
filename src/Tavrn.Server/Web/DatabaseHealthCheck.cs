using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Tavrn.Hosting.Storage;

namespace Tavrn.Server.Web;

/// <summary>The Server counts as healthy while its database answers.</summary>
internal sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly Database _database;

    public DatabaseHealthCheck(Database database)
    {
        _database = database;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await _database.ReadAsync(ReadOne, cancellationToken);
        return HealthCheckResult.Healthy();
    }

    private static long ReadOne(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        return (long)command.ExecuteScalar()!;
    }
}
