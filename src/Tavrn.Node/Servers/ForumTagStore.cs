using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for the tags of forums. Which posts have them is in <see cref="Chat.PostStore"/>.</summary>
internal static class ForumTagStore
{
    private const string ListSql = """
        SELECT tag_id, name FROM forum_tags
        WHERE server_number = $server AND channel_id = $channel ORDER BY position
        """;

    private const string SetSql = """
        INSERT INTO forum_tags (server_number, tag_id, channel_id, name, position)
        VALUES ($server, $tag, $channel, $name, $position)
        ON CONFLICT DO UPDATE SET name = excluded.name, position = excluded.position
        """;

    // The database also takes it from the posts.
    private const string RemoveSql = "DELETE FROM forum_tags WHERE server_number = $server AND tag_id = $tag";

    /// <summary>Lists the tags of a forum in their order.</summary>
    public static List<ForumTag> List(SqliteConnection connection, ServerNumber server, long channel)
    {
        return connection.ReadAll(
            ListSql,
            row => new ForumTag { TagId = (ulong)row.GetInt64(0), Name = row.GetString(1) },
            ("$server", server.Value),
            ("$channel", channel));
    }

    /// <summary>Adds a tag, or changes the one with this ID.</summary>
    public static void Set(SqliteConnection connection, ServerNumber server, long channel, ForumTag tag, int position)
    {
        connection.Run(
            SetSql,
            ("$server", server.Value),
            ("$tag", (long)tag.TagId),
            ("$channel", channel),
            ("$name", tag.Name),
            ("$position", position));
    }

    public static void Remove(SqliteConnection connection, ServerNumber server, long tag)
    {
        connection.Run(RemoveSql, ("$server", server.Value), ("$tag", tag));
    }
}
