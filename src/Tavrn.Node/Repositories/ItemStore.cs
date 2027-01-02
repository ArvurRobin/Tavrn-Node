using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Files;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Repositories;

/// <summary>
/// SQL for stickers, GIFs and custom emojis. An item belongs to one Server. Others on the same Node can use it without
/// a copy, and are noted for that.
/// </summary>
internal static class ItemStore
{
    private const string Columns = """
        repository_items.item_id, kind, repository_items.name, media_type, width, height, size, added_by,
        repository_items.server_number <> $server
        """;

    private const string FromItems = """
        FROM repository_items JOIN servers ON servers.server_number = repository_items.server_number
            LEFT JOIN foreign_items ON foreign_items.item_id = repository_items.item_id
                AND foreign_items.server_number = $server
        """;

    // Nobody can use the items of a Server that is closed.
    private const string IsKnownHere = """
        repository_items.item_id = $item AND (repository_items.server_number = $server OR (
            foreign_items.item_id IS NOT NULL AND deleted_at IS NULL AND suspended_at IS NULL))
        """;

    private const string FindSql = $"""
        SELECT {Columns}, COALESCE(is_hidden, 0) {FromItems} WHERE {IsKnownHere}
        """;

    private const string FindContentSql = $"""
        SELECT repository_items.name, hash, media_type {FromItems} JOIN files USING (file_number)
        WHERE {IsKnownHere} AND COALESCE(is_hidden, 0) = 0
        """;

    private const string FindElsewhereSql = $"""
        SELECT {Columns}, 0
        FROM repository_items JOIN servers USING (server_number) JOIN server_members USING (server_number)
        WHERE item_id = $item AND account_id = $account AND deleted_at IS NULL AND suspended_at IS NULL
        """;

    private const string ListSql = $"""
        SELECT {Columns}, 0 FROM repository_items
        WHERE server_number = $server AND kind = $kind AND item_id > $after ORDER BY item_id LIMIT $most
        """;

    private const string ListForeignSql = $"""
        SELECT {Columns}, is_hidden
        FROM foreign_items JOIN repository_items USING (item_id)
            JOIN servers ON servers.server_number = repository_items.server_number
        WHERE foreign_items.server_number = $server AND foreign_items.item_id > $after AND kind = $kind
            AND (is_hidden = 0 OR $withHidden) AND deleted_at IS NULL AND suspended_at IS NULL
        ORDER BY foreign_items.item_id LIMIT $most
        """;

    private const string CountSql = """
        SELECT COUNT(*) FROM repository_items WHERE server_number = $server AND kind = $kind
        """;

    private const string IsNameTakenSql = """
        SELECT EXISTS (
            SELECT 1 FROM repository_items WHERE server_number = $server AND kind = $kind AND name = $name)
        """;

    private const string AddSql = """
        INSERT INTO repository_items (
            item_id, server_number, kind, name, added_by, added_at, size, file_number, media_type, width, height)
        SELECT upload_id, server_number, item_kind, $name, account_id, $now, size, file_number, media_type, width,
            height
        FROM uploads WHERE upload_id = $upload AND server_number = $server
        """;

    private const string RemoveSql = "DELETE FROM repository_items WHERE item_id = $item AND server_number = $server";

    private const string ListOfAdderSql = """
        SELECT server_number, item_id FROM repository_items
        WHERE added_by = $account AND ($server IS NULL OR server_number = $server)
        """;

    private const string ListUsersSql = "SELECT server_number FROM foreign_items WHERE item_id = $item";

    private const string AddForeignSql = """
        INSERT OR IGNORE INTO foreign_items (server_number, item_id) VALUES ($server, $item)
        """;

    private const string SetHiddenSql = """
        UPDATE foreign_items SET is_hidden = $isHidden WHERE server_number = $server AND item_id = $item
        """;

    /// <summary>Returns an item of the Server, or one of another Server that was used here before.</summary>
    public static RepositoryItem? Find(SqliteConnection connection, ServerNumber server, long item)
    {
        return connection.ReadFirst(FindSql, Read, ("$server", server.Value), ("$item", item));
    }

    /// <summary>Returns the picture of an item, unless it is hidden here.</summary>
    public static FileContent? FindContent(SqliteConnection connection, ServerNumber server, long item)
    {
        return connection.ReadFirst(
            FindContentSql,
            row => new FileContent(item, row.GetString(0), row.GetBytes(1), (MediaType)row.GetInt64(2)),
            ("$server", server.Value),
            ("$item", item));
    }

    /// <summary>Returns an item of any Server on which someone is a member.</summary>
    public static RepositoryItem? FindElsewhere(
        SqliteConnection connection,
        ServerNumber server,
        AccountId account,
        long item)
    {
        return connection.ReadFirst(
            FindElsewhereSql,
            Read,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$item", item));
    }

    public static List<RepositoryItem> List(
        SqliteConnection connection,
        ServerNumber server,
        ItemKind kind,
        long after,
        int most)
    {
        return connection.ReadAll(
            ListSql,
            Read,
            ("$server", server.Value),
            ("$kind", (long)kind),
            ("$after", after),
            ("$most", most));
    }

    /// <summary>Lists the items of other Servers that were used on this one.</summary>
    public static List<RepositoryItem> ListForeign(
        SqliteConnection connection,
        ServerNumber server,
        ItemKind kind,
        bool withHidden,
        long after,
        int most)
    {
        return connection.ReadAll(
            ListForeignSql,
            Read,
            ("$server", server.Value),
            ("$kind", (long)kind),
            ("$withHidden", withHidden ? 1 : 0),
            ("$after", after),
            ("$most", most));
    }

    public static long Count(SqliteConnection connection, ServerNumber server, ItemKind kind)
    {
        return (long)connection.ReadValue(CountSql, ("$server", server.Value), ("$kind", (long)kind))!;
    }

    public static bool IsNameTaken(SqliteConnection connection, ServerNumber server, ItemKind kind, string name)
    {
        return connection.ReadAnswer(
            IsNameTakenSql,
            ("$server", server.Value),
            ("$kind", (long)kind),
            ("$name", name));
    }

    /// <summary>Turns a finished upload into an item, which keeps the ID of the upload.</summary>
    public static void Add(SqliteConnection connection, ServerNumber server, long upload, string name, long now)
    {
        connection.Run(
            AddSql,
            ("$upload", upload),
            ("$server", server.Value),
            ("$name", name),
            ("$now", now));
        UploadStore.Remove(connection, server, upload);
    }

    public static void Remove(SqliteConnection connection, ServerNumber server, long item)
    {
        connection.Run(RemoveSql, ("$item", item), ("$server", server.Value));
    }

    /// <summary>Lists what someone has added, on one Server or on all.</summary>
    public static List<(ServerNumber Server, long Item)> ListOf(
        SqliteConnection connection,
        AccountId account,
        ServerNumber? server)
    {
        return connection.ReadAll(
            ListOfAdderSql,
            row => (new ServerNumber(row.GetInt64(0)), row.GetInt64(1)),
            ("$account", account.Value),
            ("$server", server?.Value));
    }

    /// <summary>Lists the other Servers on which an item was used.</summary>
    public static List<ServerNumber> ListUsers(SqliteConnection connection, long item)
    {
        return connection.ReadAll(ListUsersSql, row => new ServerNumber(row.GetInt64(0)), ("$item", item));
    }

    /// <summary>Notes that an item of another Server is used on this one.</summary>
    public static void AddForeign(SqliteConnection connection, ServerNumber server, long item)
    {
        connection.Run(AddForeignSql, ("$server", server.Value), ("$item", item));
    }

    /// <returns>False if no such item was used here.</returns>
    public static bool SetHidden(SqliteConnection connection, ServerNumber server, long item, bool isHidden)
    {
        return connection.Run(
            SetHiddenSql,
            ("$server", server.Value),
            ("$item", item),
            ("$isHidden", isHidden ? 1 : 0)) == 1;
    }

    private static RepositoryItem Read(SqliteRow row)
    {
        bool isForeign = row.GetBoolean(8);
        return new RepositoryItem
        {
            ItemId = (ulong)row.GetInt64(0),
            Kind = (ItemKind)row.GetInt64(1),
            Name = row.GetString(2),
            MediaType = MediaTypes.GetName((MediaType)row.GetInt64(3)),
            Width = (uint)row.GetInt64(4),
            Height = (uint)row.GetInt64(5),
            Size = (ulong)row.GetInt64(6),

            // People here do not have to know who is a member of the other Server.
            AddedById = isForeign ? 0 : (ulong)row.GetInt64(7),
            IsForeign = isForeign,
            IsHidden = row.GetBoolean(9),
        };
    }
}
