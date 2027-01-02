using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Chat;

/// <summary>SQL for threads.</summary>
internal static class ThreadStore
{
    private const string AddSql = """
        INSERT INTO threads (server_number, thread_id, channel_id, message_id, name, created_by)
        VALUES ($server, $thread, $channel, $message, $name, $creator)
        """;

    private const string FindSql = """
        SELECT thread_id, channel_id, message_id, name, created_by FROM threads
        WHERE server_number = $server AND thread_id = $thread
        """;

    private const string FindOfMessageSql = """
        SELECT thread_id FROM threads
        WHERE server_number = $server AND channel_id = $channel AND message_id = $message
        """;

    private const string RenameSql = """
        UPDATE threads SET name = $name WHERE server_number = $server AND thread_id = $thread
        """;

    private const string RemoveSql = "DELETE FROM threads WHERE server_number = $server AND thread_id = $thread";

    // The title of a post is hidden together with the messages of its author. Forums have the kind 3.
    private const string Columns = """
        SELECT thread_id, channel_id, message_id,
            CASE WHEN deletes_messages = 1 AND EXISTS (
                SELECT 1 FROM channels WHERE channels.server_number = threads.server_number
                    AND channels.channel_id = threads.channel_id AND kind = 3) THEN '' ELSE name END,
            CASE WHEN username IS NULL OR deleted_at IS NOT NULL THEN 0 ELSE created_by END,
            last_message_id,
            (SELECT group_concat(tag_id, ' ') FROM post_tags
                WHERE post_tags.server_number = threads.server_number AND post_tags.thread_id = threads.thread_id)
        FROM threads JOIN accounts ON account_id = created_by
        WHERE server_number = $server
        """;

    private const string DescribeSql = $"{Columns} AND thread_id = $thread";

    private const string ListSql = $"""
        {Columns} AND channel_id = $channel AND message_id < $before
        ORDER BY message_id DESC LIMIT $most
        """;

    private const string HasTags = """
        ($tagCount = 0 OR $tagCount = (
            SELECT COUNT(*) FROM post_tags
            WHERE post_tags.server_number = threads.server_number AND post_tags.thread_id = threads.thread_id
                AND tag_id IN (SELECT value FROM json_each($tags))))
        """;

    private const string ListNewestPostsSql = $"""
        {Columns} AND channel_id = $channel AND message_id < $before AND {HasTags}
        ORDER BY message_id DESC LIMIT $most
        """;

    private const string ListActivePostsSql = $"""
        {Columns} AND channel_id = $channel AND last_message_id < $before AND {HasTags}
        ORDER BY last_message_id DESC LIMIT $most
        """;

    public static void Add(SqliteConnection connection, ServerNumber server, ThreadRow thread)
    {
        connection.Run(
            AddSql,
            ("$server", server.Value),
            ("$thread", thread.Id),
            ("$channel", thread.Channel),
            ("$message", thread.Message),
            ("$name", thread.Name),
            ("$creator", thread.Creator.Value));
    }

    /// <summary>Returns a thread of this Server, or nothing if there is none.</summary>
    public static ThreadRow? Find(SqliteConnection connection, ServerNumber server, long thread)
    {
        return connection.ReadFirst(
            FindSql,
            row => new ThreadRow(
                row.GetInt64(0),
                row.GetInt64(1),
                row.GetInt64(2),
                row.GetString(3),
                new AccountId(row.GetInt64(4))),
            ("$server", server.Value),
            ("$thread", thread));
    }

    /// <summary>Returns the thread that was started from a message, or nothing.</summary>
    public static long? FindOf(SqliteConnection connection, ServerNumber server, MessageRow message)
    {
        return connection.ReadValue(
            FindOfMessageSql,
            ("$server", server.Value),
            ("$channel", message.Place.Channel),
            ("$message", message.Id)) as long?;
    }

    public static void Rename(SqliteConnection connection, ServerNumber server, long thread, string name)
    {
        connection.Run(RenameSql, ("$server", server.Value), ("$thread", thread), ("$name", name));
    }

    /// <summary>Deletes the thread itself. Its messages are deleted by <see cref="MessageRemover"/>.</summary>
    public static void Remove(SqliteConnection connection, ServerNumber server, long thread)
    {
        connection.Run(RemoveSql, ("$server", server.Value), ("$thread", thread));
    }

    /// <summary>Returns a thread the way apps see it, or nothing if it is deleted.</summary>
    public static Thread? Describe(SqliteConnection connection, ServerNumber server, long thread)
    {
        return connection.ReadFirst(DescribeSql, Read, ("$server", server.Value), ("$thread", thread));
    }

    /// <summary>Returns the threads of a channel, the newest first.</summary>
    public static List<Thread> List(
        SqliteConnection connection,
        ServerNumber server,
        long channel,
        long before,
        int most)
    {
        return connection.ReadAll(
            ListSql,
            Read,
            ("$server", server.Value),
            ("$channel", channel),
            ("$before", before),
            ("$most", most));
    }

    /// <summary>Returns the posts of a forum in the order that the query wants.</summary>
    public static List<Thread> ListPosts(SqliteConnection connection, ServerNumber server, PostQuery query, int most)
    {
        return connection.ReadAll(
            query.IsNewestFirst ? ListNewestPostsSql : ListActivePostsSql,
            Read,
            ("$server", server.Value),
            ("$channel", query.Channel),
            ("$before", query.Before),
            ("$tags", $"[{string.Join(',', query.Tags)}]"),
            ("$tagCount", query.Tags.Count),
            ("$most", most));
    }

    private static Thread Read(SqliteRow row)
    {
        string[] tags = row.GetStringOrNull(6)?.Split(' ') ?? [];
        return new Thread
        {
            ThreadId = (ulong)row.GetInt64(0),
            ChannelId = (ulong)row.GetInt64(1),
            MessageId = (ulong)row.GetInt64(2),
            Name = row.GetString(3),
            CreatedBy = (ulong)row.GetInt64(4),
            LastMessageId = (ulong)row.GetInt64(5),
            TagIds = { tags.Select(tag => ulong.Parse(tag, CultureInfo.InvariantCulture)) },
        };
    }
}
