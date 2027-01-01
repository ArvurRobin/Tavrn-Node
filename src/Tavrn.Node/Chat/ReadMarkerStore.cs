using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>SQL for what members have read. It is never shown to anyone else.</summary>
internal static class ReadMarkerStore
{
    private const string SetSql = """
        INSERT INTO read_markers (server_number, account_id, channel_id, thread_id, message_id)
        VALUES ($server, $account, $channel, $thread, $message)
        ON CONFLICT DO UPDATE SET message_id = excluded.message_id WHERE excluded.message_id > message_id
        """;

    // The marker of the whole Server, on the newest message of all channels.
    private const string StartSql = """
        INSERT INTO read_markers (server_number, account_id, channel_id, thread_id, message_id)
        SELECT $server, $account, 0, 0, COALESCE(MAX((
            SELECT MAX(message_id) FROM messages
            WHERE messages.server_number = $server AND messages.channel_id = channels.channel_id
                AND messages.thread_id = 0)), 0)
        FROM channels WHERE channels.server_number = $server
        """;

    // All channels, and the threads that the member has opened before. The marker of the whole Server counts as well.
    private const string ListUnreadSql = """
        WITH places AS (
            SELECT channels.channel_id, 0 AS thread_id, COALESCE(message_id, 0) AS read_id
            FROM channels LEFT JOIN read_markers ON read_markers.server_number = $server AND account_id = $account
                AND read_markers.channel_id = channels.channel_id AND thread_id = 0
            WHERE channels.server_number = $server
            UNION ALL
            SELECT channel_id, thread_id, message_id FROM read_markers
            WHERE server_number = $server AND account_id = $account AND thread_id <> 0
        )
        SELECT channel_id, thread_id, MAX(read_id, COALESCE((
                SELECT message_id FROM read_markers
                WHERE server_number = $server AND account_id = $account AND channel_id = 0 AND thread_id = 0), 0)),
            COALESCE((
                SELECT MAX(messages.message_id) FROM messages
                WHERE messages.server_number = $server AND messages.channel_id = places.channel_id
                    AND messages.thread_id = places.thread_id), 0)
        FROM places
        """;

    private const string CountMentionsSql = """
        SELECT COUNT(DISTINCT message_id) FROM mentions
        WHERE server_number = $server AND channel_id = $channel AND thread_id = $thread AND message_id > $read
            AND (target_kind = 4
                OR (target_kind = 1 AND target_id = $account)
                OR (target_kind = 2 AND target_id = $role)
                OR (target_kind = 3 AND EXISTS (
                    SELECT 1 FROM group_members
                    WHERE group_members.server_number = $server AND account_id = $account
                        AND group_id = target_id)))
        """;

    /// <summary>Moves a marker forward. It never goes back.</summary>
    public static void Set(
        SqliteConnection connection,
        ServerNumber server,
        AccountId account,
        Place place,
        long message)
    {
        connection.Run(
            SetSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$channel", place.Channel),
            ("$thread", place.Thread),
            ("$message", message));
    }

    /// <summary>Lets a new member begin with everything read, because nobody wants to catch up on years.</summary>
    public static void Start(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        connection.Run(StartSql, ("$server", server.Value), ("$account", account.Value));
    }

    /// <summary>Lists the places with something new, without the number of mentions.</summary>
    public static List<Unread> ListUnread(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        List<Unread> places = connection.ReadAll(
            ListUnreadSql,
            reader => new Unread
            {
                ChannelId = (ulong)reader.GetInt64(0),
                ThreadId = (ulong)reader.GetInt64(1),
                ReadMessageId = (ulong)reader.GetInt64(2),
                NewestMessageId = (ulong)reader.GetInt64(3),
            },
            ("$server", server.Value),
            ("$account", account.Value));
        places.RemoveAll(place => place.NewestMessageId <= place.ReadMessageId);
        return places;
    }

    /// <summary>Counts the unread messages of a place that mention the member, alone or together with others.</summary>
    public static uint CountMentions(
        SqliteConnection connection,
        ServerNumber server,
        MemberAccess member,
        Unread place)
    {
        return (uint)(long)connection.ReadValue(
            CountMentionsSql,
            ("$server", server.Value),
            ("$channel", (long)place.ChannelId),
            ("$thread", (long)place.ThreadId),
            ("$read", (long)place.ReadMessageId),
            ("$account", member.Account.Value),
            ("$role", member.Role.Id))!;
    }
}
