using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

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

    // Forums have the kind 3. In other channels, the name of a thread stays, because it is about someone's message.
    private const string ClearTitlesSql = """
        UPDATE threads SET name = ''
        WHERE created_by = $author AND ($server IS NULL OR server_number = $server) AND message_id <= $last
            AND EXISTS (SELECT 1 FROM channels WHERE channels.server_number = threads.server_number
                AND channels.channel_id = threads.channel_id AND kind = 3)
        """;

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
    public static void ClearTitles(
        SqliteConnection connection,
        AccountId author,
        ServerNumber? server,
        long lastMessage)
    {
        connection.Run(
            ClearTitlesSql,
            ("$author", author.Value),
            ("$server", server?.Value),
            ("$last", lastMessage));
    }
}
