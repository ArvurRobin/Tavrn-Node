using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Chat;

/// <summary>SQL that deletes many messages, a few at a time.</summary>
internal static class RemovalStore
{
    private const string FindNextSql = """
        SELECT removal_id, server_number, channel_id, thread_id, account_id, last_message_id
        FROM message_removals ORDER BY removal_id LIMIT 1
        """;

    private const string FinishSql = "DELETE FROM message_removals WHERE removal_id = $removal";

    private const string RemoveOfChannelSql = """
        DELETE FROM messages WHERE message_id IN (
            SELECT message_id FROM messages WHERE server_number = $server AND channel_id = $channel LIMIT $most)
        """;

    // A thread that is gone no longer knows its channel, so this looks for it in all of them.
    private const string RemoveOfThreadSql = """
        DELETE FROM messages WHERE message_id IN (
            SELECT message_id FROM messages
            WHERE server_number = $server AND thread_id = $thread
                AND channel_id IN (SELECT channel_id FROM channels WHERE server_number = $server)
            LIMIT $most)
        """;

    private const string RemoveOfServerSql = """
        DELETE FROM messages WHERE message_id IN (
            SELECT message_id FROM messages WHERE server_number = $server LIMIT $most)
        """;

    private const string ListOfAuthorSql = """
        SELECT server_number, message_id FROM messages
        WHERE author_id = $author AND server_number = $server AND message_id <= $last LIMIT $most
        """;

    private const string ListOfAuthorEverywhereSql = """
        SELECT server_number, message_id FROM messages WHERE author_id = $author AND message_id <= $last LIMIT $most
        """;

    private const string ForgetMarksSql = """
        DELETE FROM reactions WHERE account_id = $author AND server_number = $server AND message_id <= $last;
        DELETE FROM poll_votes WHERE account_id = $author AND server_number = $server AND message_id <= $last;
        """;

    private const string ForgetMarksEverywhereSql = """
        DELETE FROM reactions WHERE account_id = $author AND message_id <= $last;
        DELETE FROM poll_votes WHERE account_id = $author AND message_id <= $last;
        """;

    /// <summary>Returns the oldest entry of the list, or nothing if it is empty.</summary>
    public static RemovalRow? FindNext(SqliteConnection connection)
    {
        return connection.ReadFirst(
            FindNextSql,
            reader => new RemovalRow(
                reader.GetInt64(0),
                reader.GetValue(1) is long server ? new ServerNumber(server) : null,
                reader.GetValue(2) as long?,
                reader.GetValue(3) as long?,
                reader.GetValue(4) is long author ? new AccountId(author) : null,
                reader.GetInt64(5)));
    }

    public static void Finish(SqliteConnection connection, RemovalRow removal)
    {
        connection.Run(FinishSql, ("$removal", removal.Id));
    }

    /// <summary>Deletes messages of a channel or thread that no longer exists, without leaving a trace.</summary>
    /// <returns>How many there were. Fewer than asked for means that none are left.</returns>
    public static int RemovePlace(SqliteConnection connection, RemovalRow removal, int most)
    {
        return removal.Channel is long channel
            ? connection.Run(
                RemoveOfChannelSql,
                ("$server", removal.Server!.Value.Value),
                ("$channel", channel),
                ("$most", most))
            : connection.Run(
                RemoveOfThreadSql,
                ("$server", removal.Server!.Value.Value),
                ("$thread", removal.Thread),
                ("$most", most));
    }

    /// <summary>The same for a whole Server.</summary>
    public static int RemoveServer(SqliteConnection connection, ServerNumber server, int most)
    {
        return connection.Run(RemoveOfServerSql, ("$server", server.Value), ("$most", most));
    }

    /// <summary>
    /// Deletes messages of an author. The empty places stay, because they are among the messages of others.
    /// </summary>
    /// <returns>How many there were. Fewer than asked for means that none are left.</returns>
    public static int ClearAuthor(SqliteConnection connection, RemovalRow removal, int most)
    {
        List<(ServerNumber Server, long Message)> messages = connection.ReadAll(
            removal.Server is null ? ListOfAuthorEverywhereSql : ListOfAuthorSql,
            reader => (new ServerNumber(reader.GetInt64(0)), reader.GetInt64(1)),
            ("$author", removal.Author!.Value.Value),
            ("$server", removal.Server?.Value),
            ("$last", removal.LastMessage),
            ("$most", most));
        foreach ((ServerNumber server, long message) in messages)
        {
            MessageStore.Clear(connection, server, message);
        }

        return messages.Count;
    }

    /// <summary>Takes back the reactions and votes of an author.</summary>
    public static void ForgetMarks(SqliteConnection connection, RemovalRow removal)
    {
        connection.Run(
            removal.Server is null ? ForgetMarksEverywhereSql : ForgetMarksSql,
            ("$author", removal.Author!.Value.Value),
            ("$server", removal.Server?.Value),
            ("$last", removal.LastMessage));
    }
}
