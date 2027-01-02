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

    private const string HasRemovedTitlesSql = "SELECT EXISTS (SELECT 1 FROM removed_titles)";

    // The index needs the old text to find its words.
    private const string ForgetTitlesSql = """
        INSERT INTO title_search (title_search, rowid, text, place)
        SELECT 'delete', message_id, text, place FROM removed_titles ORDER BY message_id LIMIT $most;
        DELETE FROM removed_titles
        WHERE message_id IN (SELECT message_id FROM removed_titles ORDER BY message_id LIMIT $most);
        """;

    /// <summary>Tells whether the search still contains titles of deleted posts.</summary>
    public static bool HasRemovedTitles(SqliteConnection connection)
    {
        return connection.ReadAnswer(HasRemovedTitlesSql);
    }

    /// <summary>Removes titles of deleted posts from the search.</summary>
    public static void ForgetTitles(SqliteConnection connection, int most)
    {
        connection.Run(ForgetTitlesSql, ("$most", most));
    }

    /// <summary>Returns the oldest entry of the list, or nothing if it is empty.</summary>
    public static RemovalRow? FindNext(SqliteConnection connection)
    {
        return connection.ReadFirst(
            FindNextSql,
            row => new RemovalRow(
                row.GetInt64(0),
                row.GetInt64OrNull(1) is long server ? new ServerNumber(server) : null,
                row.GetInt64OrNull(2),
                row.GetInt64OrNull(3),
                row.GetInt64OrNull(4) is long author ? new AccountId(author) : null,
                row.GetInt64(5)));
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
            row => (new ServerNumber(row.GetInt64(0)), row.GetInt64(1)),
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
