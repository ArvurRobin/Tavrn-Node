using Tavrn.Hosting.Storage;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Storage;

public sealed class UniqueEmailsTests : IDisposable
{
    private const int LastSchemaBefore = 7;

    private readonly TemporaryFolder _temporary = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Fact]
    public async Task Update_WithTheSameAddressTwice_KeepsItForOneAccount()
    {
        SchemaChange[] changes = [.. SchemaChanges.FromAssembly(typeof(NodeHost).Assembly)];
        await using (Database old = Open(changes[..LastSchemaBefore]))
        {
            await old.WriteAsync(
                connection => connection.Run("""
                    INSERT INTO accounts (account_id, username, is_node_admin, created_at, email) VALUES
                        (1000001, 'anna', 0, 0, 'anna@example.org'),
                        (1000002, 'bert', 0, 0, 'ANNA@example.org'),
                        (1000003, 'clara', 0, 0, 'clara@example.org'),
                        (1000004, 'dora', 0, 0, NULL)
                    """),
                TestEnd);
        }

        await using Database updated = Open(changes);
        object? emails = await updated.ReadAsync(
            connection => connection.ReadValue(
                "SELECT group_concat(COALESCE(email, '-'), ' ' ORDER BY account_id) FROM accounts"),
            TestEnd);

        Assert.Equal("anna@example.org - clara@example.org -", emails);
    }

    private Database Open(SchemaChange[] changes)
    {
        string file = _temporary.File("tavrn.db");
        Assert.True(Database.TryOpen(file, changes, TimeProvider.System, out Database? database));
        return database;
    }
}
