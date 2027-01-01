using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Chat;

/// <summary>
/// Notes which messages have to be deleted. The actual work can take long and is done by <see cref="MessageRemover"/>.
/// </summary>
internal static class MessageRemovals
{
    private const string AddSql = """
        INSERT INTO message_removals (server_number, channel_id, thread_id, account_id, last_message_id)
        VALUES ($server, $channel, $thread, $account, $last)
        """;

    /// <summary>Notes the messages of a channel that was just deleted, with all its threads.</summary>
    public static void AddChannel(SqliteConnection connection, ServerNumber server, long channel)
    {
        Add(connection, server, channel, thread: null, account: null);
    }

    public static void AddThread(SqliteConnection connection, ServerNumber server, long thread)
    {
        Add(connection, server, channel: null, thread, account: null);
    }

    /// <summary>Notes what someone has written so far.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="account">Whose messages.</param>
    /// <param name="server">On which Server, or nothing for all.</param>
    public static void AddAuthor(SqliteConnection connection, AccountId account, ServerNumber? server)
    {
        Add(connection, server, channel: null, thread: null, account);
    }

    private static void Add(
        SqliteConnection connection,
        ServerNumber? server,
        long? channel,
        long? thread,
        AccountId? account)
    {
        connection.Run(
            AddSql,
            ("$server", server?.Value),
            ("$channel", channel),
            ("$thread", thread),
            ("$account", account?.Value),
            ("$last", MessageStore.ReadNewest(connection)));
    }
}
