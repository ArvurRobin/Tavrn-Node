using Tavrn.Hosting.Storage;
using Tavrn.Node.Events;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Storage;

public sealed class EventLogUpdateTests : IDisposable
{
    private const int LastSchemaBefore = 12;

    private readonly TemporaryFolder _temporary = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Theory]
    [InlineData("DELETE FROM event_log WHERE event_id = 1", 1)]
    [InlineData("DELETE FROM event_log", 0)]
    public async Task Update_KeepsTheEventsAndNeverRepeatsANumber(string deletion, long remaining)
    {
        SchemaChange[] changes = [.. SchemaChanges.FromAssembly(typeof(NodeHost).Assembly)];
        await using (Database old = Open(changes[..LastSchemaBefore]))
        {
            await old.WriteAsync(
                connection =>
                {
                    connection.Run("""
                        INSERT INTO accounts (account_id, username, is_node_admin, created_at)
                        VALUES (1000001, 'anna', 0, 0)
                        """);
                    connection.Run("INSERT INTO event_log (kind, account_id) VALUES (1, 1000001), (2, 1000001)");
                    return connection.Run(deletion);
                },
                TestEnd);
        }

        await using Database updated = Open(changes);
        Assert.Equal(remaining, await updated.ReadAsync(
            connection => connection.ReadValue("SELECT COUNT(*) FROM event_log WHERE kind = 2"),
            TestEnd));

        // Apps remember the number of the last event that they have seen.
        Assert.Equal(2, await updated.ReadAsync(EventLog.ReadNewest, TestEnd));
        await updated.WriteAsync(
            connection =>
            {
                EventLog.Add(connection, EventKind.AccountChanged, new Node.Accounts.AccountId(1_000_001));
                return true;
            },
            TestEnd);
        Assert.Equal(3, await updated.ReadAsync(EventLog.ReadNewest, TestEnd));
    }

    private Database Open(SchemaChange[] changes)
    {
        string file = _temporary.File("tavrn.db");
        Assert.True(Database.TryOpen(file, changes, TimeProvider.System, out Database? database));
        return database;
    }
}
