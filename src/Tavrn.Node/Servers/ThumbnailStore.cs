using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Files;

namespace Tavrn.Node.Servers;

/// <summary>SQL for the thumbnails of channels. Each channel has one at most.</summary>
internal static class ThumbnailStore
{
    private const string AddSql = """
        INSERT INTO channel_thumbnails (thumbnail_id, server_number, channel_id, size, file_number, media_type)
        SELECT upload_id, server_number, $channel, size, file_number, media_type
        FROM uploads WHERE upload_id = $upload AND server_number = $server
        """;

    private const string FindSql = """
        SELECT channel_id, hash, media_type FROM channel_thumbnails JOIN files USING (file_number)
        WHERE thumbnail_id = $thumbnail AND server_number = $server
        """;

    private const string RemoveSql = """
        DELETE FROM channel_thumbnails WHERE thumbnail_id = $thumbnail AND server_number = $server
        """;

    private const string RemoveOfChannelSql = """
        DELETE FROM channel_thumbnails WHERE server_number = $server AND channel_id = $channel
        """;

    /// <summary>Turns a finished upload into the thumbnail of a channel that has none.</summary>
    public static void Add(SqliteConnection connection, ServerNumber server, long channel, long upload)
    {
        connection.Run(AddSql, ("$channel", channel), ("$upload", upload), ("$server", server.Value));
        UploadStore.Remove(connection, server, upload);
    }

    /// <summary>Returns a thumbnail of this Server, or nothing if there is none.</summary>
    public static FoundAttachment? Find(SqliteConnection connection, ServerNumber server, long thumbnail)
    {
        return connection.ReadFirst(
            FindSql,
            row => new FoundAttachment(
                row.GetInt64(0),
                new FileContent(thumbnail, "thumbnail", row.GetBytes(1), (MediaType)row.GetInt64(2))),
            ("$thumbnail", thumbnail),
            ("$server", server.Value));
    }

    public static void Remove(SqliteConnection connection, ServerNumber server, long thumbnail)
    {
        connection.Run(RemoveSql, ("$thumbnail", thumbnail), ("$server", server.Value));
    }

    public static void RemoveOfChannel(SqliteConnection connection, ServerNumber server, long channel)
    {
        connection.Run(RemoveOfChannelSql, ("$server", server.Value), ("$channel", channel));
    }
}
