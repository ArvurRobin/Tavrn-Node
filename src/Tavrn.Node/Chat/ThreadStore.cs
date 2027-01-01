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

    private const string Columns = """
        SELECT thread_id, channel_id, threads.message_id, name,
            CASE WHEN username IS NULL OR deleted_at IS NOT NULL THEN 0 ELSE created_by END,
            COALESCE((SELECT MAX(messages.message_id) FROM messages
                WHERE messages.server_number = threads.server_number AND messages.channel_id = threads.channel_id
                    AND messages.thread_id = threads.thread_id), 0)
        FROM threads JOIN accounts ON account_id = created_by
        WHERE server_number = $server
        """;

    private const string DescribeSql = $"{Columns} AND thread_id = $thread";

    private const string ListSql = $"""
        {Columns} AND channel_id = $channel AND threads.message_id < $before
        ORDER BY threads.message_id DESC LIMIT $most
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
            reader => new ThreadRow(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetString(3),
                new AccountId(reader.GetInt64(4))),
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

    private static Thread Read(SqliteDataReader reader)
    {
        return new Thread
        {
            ThreadId = (ulong)reader.GetInt64(0),
            ChannelId = (ulong)reader.GetInt64(1),
            MessageId = (ulong)reader.GetInt64(2),
            Name = reader.GetString(3),
            CreatedBy = (ulong)reader.GetInt64(4),
            LastMessageId = (ulong)reader.GetInt64(5),
        };
    }
}
