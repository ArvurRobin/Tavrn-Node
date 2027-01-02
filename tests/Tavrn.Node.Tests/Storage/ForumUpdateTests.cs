using Tavrn.Hosting.Storage;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Storage;

public sealed class ForumUpdateTests : IDisposable
{
    private const int LastSchemaBefore = 17;
    private const int SchemaOfForums = 18;

    private readonly TemporaryFolder _temporary = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Fact]
    public async Task Update_FindsTheNewestMessageOfEachThread()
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
                    connection.Run("""
                        INSERT INTO servers
                            (server_number, server_id, name, display_name, join_mode, is_listed, owner_id, created_at)
                        VALUES (1, randomblob(16), 'Tavern', 'Tavern', 1, 1, 1000001, 0)
                        """);
                    connection.Run("""
                        INSERT INTO channels (server_number, channel_id, kind, name, topic, position)
                        VALUES (1, 5, 1, 'general', '', 0)
                        """);
                    connection.Run("""
                        INSERT INTO threads (server_number, thread_id, channel_id, message_id, name, created_by)
                        VALUES (1, 7, 5, 1, 'used', 1000001), (1, 8, 5, 2, 'empty', 1000001)
                        """);
                    return connection.Run("""
                        INSERT INTO messages
                            (message_id, server_number, channel_id, thread_id, author_id, sent_at, text)
                        VALUES (1, 1, 5, 0, 1000001, 0, 'a'), (2, 1, 5, 0, 1000001, 0, 'b'),
                            (3, 1, 5, 7, 1000001, 0, 'c'), (4, 1, 5, 7, 1000001, 0, 'd'), (5, 1, 5, 0, 1000001, 0, 'e')
                        """);
                },
                TestEnd);
        }

        await using Database updated = Open(changes[..SchemaOfForums]);

        Assert.Equal("7:4 8:0", await updated.ReadAsync(
            connection => connection.ReadValue("""
                SELECT group_concat(thread_id || ':' || last_message_id, ' ' ORDER BY thread_id) FROM threads
                """),
            TestEnd));
    }

    [Fact]
    public async Task Update_MovesThreadsOfTextChannelsIntoTheirChannel()
    {
        SchemaChange[] changes = [.. SchemaChanges.FromAssembly(typeof(NodeHost).Assembly)];
        await using (Database old = Open(changes[..SchemaOfForums]))
        {
            await old.WriteAsync(
                connection =>
                {
                    connection.Run("""
                        INSERT INTO accounts (account_id, username, is_node_admin, created_at)
                        VALUES (1000001, 'anna', 0, 0)
                        """);
                    connection.Run("""
                        INSERT INTO servers
                            (server_number, server_id, name, display_name, join_mode, is_listed, owner_id, created_at)
                        VALUES (1, randomblob(16), 'Tavern', 'Tavern', 1, 1, 1000001, 0)
                        """);
                    connection.Run("""
                        INSERT INTO channels (server_number, channel_id, kind, name, topic, position)
                        VALUES (1, 5, 1, 'general', '', 0), (1, 6, 3, 'questions', '', 1)
                        """);
                    connection.Run("""
                        INSERT INTO threads (server_number, thread_id, channel_id, message_id, name, created_by)
                        VALUES (1, 7, 5, 1, 'talk', 1000001), (1, 8, 6, 3, 'Blue sky', 1000001)
                        """);
                    return connection.Run("""
                        INSERT INTO messages
                            (message_id, server_number, channel_id, thread_id, author_id, sent_at, text)
                        VALUES (1, 1, 5, 0, 1000001, 0, 'a'), (2, 1, 5, 7, 1000001, 0, 'b'),
                            (3, 1, 6, 8, 1000001, 0, 'c')
                        """);
                },
                TestEnd);
        }

        await using Database updated = Open(changes);

        Assert.Equal("1:0 2:0 3:8", await ReadAsync(
            updated,
            "SELECT group_concat(message_id || ':' || thread_id, ' ' ORDER BY message_id) FROM messages"));
        Assert.Equal("Blue sky", await ReadAsync(updated, "SELECT group_concat(name) FROM threads"));

        // Titles from before can be found as well.
        Assert.Equal(3L, await ReadAsync(
            updated,
            "SELECT rowid FROM title_search WHERE title_search MATCH 'place : s1 AND text : blue'"));
    }

    private static async Task<object?> ReadAsync(Database database, string sql)
    {
        return await database.ReadAsync(connection => connection.ReadValue(sql), TestEnd);
    }

    private Database Open(SchemaChange[] changes)
    {
        return TestDatabase.Open(_temporary.File("tavrn.db"), changes);
    }
}
