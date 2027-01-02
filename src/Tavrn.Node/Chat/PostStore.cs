using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>
/// SQL for what only the posts of forums have. Everything else about them is in <see cref="ThreadStore"/>.
/// </summary>
internal static class PostStore
{
    private const string SetFirstMessageSql = """
        UPDATE threads SET message_id = $message WHERE server_number = $server AND thread_id = $thread
        """;

    private const string HasAnswersSql = """
        SELECT EXISTS (
            SELECT 1 FROM messages
            WHERE server_number = $server AND channel_id = $channel AND thread_id = $thread AND author_id <> $author)
        """;

    private const string AddTagSql = """
        INSERT INTO post_tags (server_number, thread_id, tag_id) VALUES ($server, $thread, $tag)
        """;

    private const string RemoveTagsSql = "DELETE FROM post_tags WHERE server_number = $server AND thread_id = $thread";

    private const string ClearTitlesSql = """
        UPDATE threads SET name = '' WHERE (server_number, thread_id) IN (
            SELECT server_number, thread_id FROM threads
            WHERE created_by = $author AND ($server IS NULL OR server_number = $server) AND message_id <= $last
                AND name <> ''
            LIMIT $most)
        """;

    private const string HasOneFromSql = """
        SELECT EXISTS (
            SELECT 1 FROM threads
            WHERE server_number = $server AND channel_id = $channel AND source_message_id = $source)
        """;

    private const string CountPinsSql = """
        SELECT COUNT(*) FROM threads WHERE server_number = $server AND channel_id = $channel AND is_pinned = 1
        """;

    private const string SetPinSql = """
        UPDATE threads SET is_pinned = $isPinned WHERE server_number = $server AND thread_id = $thread
        """;

    private const string SetClosedBySql = """
        UPDATE threads SET closed_by = $closedBy WHERE server_number = $server AND thread_id = $thread
        """;

    /// <summary>Tells whether a forum has a post that was created from a certain message.</summary>
    public static bool HasOneFrom(SqliteConnection connection, ServerNumber server, long forum, long source)
    {
        return connection.ReadAnswer(
            HasOneFromSql,
            ("$server", server.Value),
            ("$channel", forum),
            ("$source", source));
    }

    public static long CountPins(SqliteConnection connection, ServerNumber server, long forum)
    {
        return (long)connection.ReadValue(CountPinsSql, ("$server", server.Value), ("$channel", forum))!;
    }

    public static void SetPin(SqliteConnection connection, ServerNumber server, long thread, bool isPinned)
    {
        connection.Run(
            SetPinSql,
            ("$server", server.Value),
            ("$thread", thread),
            ("$isPinned", isPinned ? 1 : 0));
    }

    public static void SetClosedBy(SqliteConnection connection, ServerNumber server, long thread, ClosedBy closedBy)
    {
        connection.Run(
            SetClosedBySql,
            ("$server", server.Value),
            ("$thread", thread),
            ("$closedBy", (long)closedBy));
    }

    /// <summary>Names the first message of a post, which can only be saved after the post itself.</summary>
    public static void SetFirstMessage(SqliteConnection connection, ServerNumber server, long thread, long message)
    {
        connection.Run(SetFirstMessageSql, ("$server", server.Value), ("$thread", thread), ("$message", message));
    }

    /// <summary>Tells whether anyone else has written something into a post that is still there.</summary>
    public static bool HasAnswers(SqliteConnection connection, ServerNumber server, ThreadRow post)
    {
        return connection.ReadAnswer(
            HasAnswersSql,
            ("$server", server.Value),
            ("$channel", post.Channel),
            ("$thread", post.Id),
            ("$author", post.Creator.Value));
    }

    /// <summary>Replaces the tags of a post.</summary>
    public static void SetTags(
        SqliteConnection connection,
        ServerNumber server,
        long thread,
        IEnumerable<ulong> tags)
    {
        connection.Run(RemoveTagsSql, ("$server", server.Value), ("$thread", thread));
        foreach (ulong tag in tags)
        {
            connection.Run(AddTagSql, ("$server", server.Value), ("$thread", thread), ("$tag", (long)tag));
        }
    }

    /// <summary>Deletes the titles of the posts that someone has written, on one Server or on all.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="author">Whose posts.</param>
    /// <param name="server">On which Server, or nothing for all.</param>
    /// <param name="lastMessage">Newer posts stay as they are.</param>
    /// <param name="most">How many at once.</param>
    /// <returns>How many there were. Fewer than asked for means that none are left.</returns>
    public static int ClearTitles(
        SqliteConnection connection,
        AccountId author,
        ServerNumber? server,
        long lastMessage,
        int most)
    {
        return connection.Run(
            ClearTitlesSql,
            ("$author", author.Value),
            ("$server", server?.Value),
            ("$last", lastMessage),
            ("$most", most));
    }
}
