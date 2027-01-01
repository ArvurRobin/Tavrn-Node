using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for the Servers themselves.</summary>
internal static class ServerStore
{
    private const string Columns = """
        servers.server_number, server_id, name, display_name, join_mode, is_listed, owner_id, suspension_reason,
        servers.deleted_at, is_deleted_by_node_admin
        """;

    private const string FindSql = $"SELECT {Columns} FROM servers WHERE server_id = $id";
    private const string ReadSql = $"SELECT {Columns} FROM servers WHERE server_number = $server";
    private const string ReadRulesSql = "SELECT rules FROM servers WHERE server_number = $server";

    private const string IsNameTakenSql = """
        SELECT EXISTS (SELECT 1 FROM servers WHERE name = $name AND server_number <> $server)
        """;

    private const string AddSql = """
        INSERT INTO servers (server_id, name, display_name, join_mode, is_listed, owner_id, created_at)
        VALUES ($id, $name, $displayName, $joinMode, $isListed, $owner, $now)
        RETURNING server_number
        """;

    private const string ChangeSql = """
        UPDATE servers
        SET name = $name, display_name = $displayName, join_mode = $joinMode, is_listed = $isListed, rules = $rules
        WHERE server_number = $server
        """;

    private const string SetOwnerSql = "UPDATE servers SET owner_id = $owner WHERE server_number = $server";

    private const string SuspendSql = """
        UPDATE servers SET suspended_at = $now, suspension_reason = $reason WHERE server_number = $server
        """;

    private const string LiftSuspensionSql = """
        UPDATE servers SET suspended_at = NULL, suspension_reason = NULL WHERE server_number = $server
        """;

    private const string ArchiveSql = """
        UPDATE servers SET deleted_at = $now, is_deleted_by_node_admin = $byNodeAdmin WHERE server_number = $server
        """;

    private const string RestoreSql = """
        UPDATE servers SET deleted_at = NULL, is_deleted_by_node_admin = 0 WHERE server_number = $server
        """;

    private const string ListListedSql = $"""
        SELECT {Columns}, (
            SELECT COUNT(*) FROM server_members JOIN accounts USING (account_id)
            WHERE server_members.server_number = servers.server_number AND accounts.deleted_at IS NULL)
        FROM servers
        WHERE is_listed = 1 AND servers.deleted_at IS NULL AND suspended_at IS NULL AND name > $after
        ORDER BY name LIMIT $most
        """;

    private const string SearchSql = $"""
        SELECT {Columns} FROM servers
        WHERE name >= $word AND name < $word || char(0x10FFFF)
        ORDER BY name LIMIT $most
        """;

    private const string ListJoinedSql = $"""
        SELECT {Columns} FROM server_members JOIN servers USING (server_number)
        WHERE account_id = $account AND (servers.deleted_at IS NULL OR owner_id = $account)
        ORDER BY name
        """;

    private const string ListOwnedSql = $"SELECT {Columns} FROM servers WHERE owner_id = $account ORDER BY name";

    private const string CountOwnedSql =
        "SELECT COUNT(*) FROM servers WHERE owner_id = $account AND deleted_at IS NULL";

    private const string RemoveSql = "DELETE FROM servers WHERE server_number = $server";
    private const string ListNumbersSql = "SELECT server_number FROM servers";

    // A test checks that this uses an index.
    internal const string FindExpiredSql = """
        SELECT server_number FROM servers WHERE deleted_at IS NOT NULL AND deleted_at <= $latest LIMIT 1
        """;

    // Nobody can restore it from then on.
    private const string ExpireSql = """
        UPDATE servers SET deleted_at = 0, is_deleted_by_node_admin = 1 WHERE server_number = $server
        """;

    /// <summary>Returns the Server with this public ID, also if it is deleted or suspended.</summary>
    public static ServerRow? Find(SqliteConnection connection, ServerId id)
    {
        return connection.ReadFirst(FindSql, ReadServer, ("$id", id.ToByteArray()));
    }

    public static ServerRow? Read(SqliteConnection connection, ServerNumber server)
    {
        return connection.ReadFirst(ReadSql, ReadServer, ("$server", server.Value));
    }

    public static string ReadRules(SqliteConnection connection, ServerNumber server)
    {
        return (string)connection.ReadValue(ReadRulesSql, ("$server", server.Value))!;
    }

    /// <summary>Tells whether another Server has the name. Upper and lower case count as the same.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="server">The Server that wants the name. A new one has no number yet, so it is 0.</param>
    /// <param name="name">The name.</param>
    public static bool IsNameTaken(SqliteConnection connection, ServerNumber server, string name)
    {
        return connection.ReadAnswer(IsNameTakenSql, ("$server", server.Value), ("$name", name));
    }

    public static ServerNumber Add(
        SqliteConnection connection,
        ServerId id,
        AccountId owner,
        CreateServerRequest server,
        long now)
    {
        return new ServerNumber((long)connection.ReadValue(
            AddSql,
            ("$id", id.ToByteArray()),
            ("$name", server.Name),
            ("$displayName", server.DisplayName),
            ("$joinMode", (long)server.JoinMode),
            ("$isListed", server.IsListed ? 1 : 0),
            ("$owner", owner.Value),
            ("$now", now))!);
    }

    public static void Change(SqliteConnection connection, ServerNumber server, ChangeServerRequest change)
    {
        connection.Run(
            ChangeSql,
            ("$server", server.Value),
            ("$name", change.Name),
            ("$displayName", change.DisplayName),
            ("$joinMode", (long)change.JoinMode),
            ("$isListed", change.IsListed ? 1 : 0),
            ("$rules", change.Rules));
    }

    public static void SetOwner(SqliteConnection connection, ServerNumber server, AccountId owner)
    {
        connection.Run(SetOwnerSql, ("$server", server.Value), ("$owner", owner.Value));
    }

    public static void Suspend(SqliteConnection connection, ServerNumber server, string reason, long now)
    {
        connection.Run(SuspendSql, ("$server", server.Value), ("$reason", reason), ("$now", now));
    }

    public static void LiftSuspension(SqliteConnection connection, ServerNumber server)
    {
        connection.Run(LiftSuspensionSql, ("$server", server.Value));
    }

    /// <summary>Moves the Server into the archive.</summary>
    public static void Archive(SqliteConnection connection, ServerNumber server, bool isByNodeAdmin, long now)
    {
        connection.Run(ArchiveSql, ("$server", server.Value), ("$byNodeAdmin", isByNodeAdmin ? 1 : 0), ("$now", now));
    }

    public static void Restore(SqliteConnection connection, ServerNumber server)
    {
        connection.Run(RestoreSql, ("$server", server.Value));
    }

    /// <summary>Lists the Servers that everyone can find, with the number of their members.</summary>
    public static List<(ServerRow Server, int Members)> ListListed(SqliteConnection connection, string after, int most)
    {
        return connection.ReadAll(
            ListListedSql,
            reader => (ReadServer(reader), reader.GetInt32(10)),
            ("$after", after),
            ("$most", most));
    }

    /// <summary>Lists all Servers whose name begins with a word. Only for Node Admins.</summary>
    public static List<ServerRow> Search(SqliteConnection connection, string word, int most)
    {
        return connection.ReadAll(SearchSql, ReadServer, ("$word", word), ("$most", most));
    }

    /// <summary>Lists the Servers of an account. Deleted ones are only there for their Owner.</summary>
    public static List<ServerRow> ListJoined(SqliteConnection connection, AccountId account)
    {
        return connection.ReadAll(ListJoinedSql, ReadServer, ("$account", account.Value));
    }

    /// <summary>Lists the Servers that belong to an account, also deleted ones.</summary>
    public static List<ServerRow> ListOwned(SqliteConnection connection, AccountId account)
    {
        return connection.ReadAll(ListOwnedSql, ReadServer, ("$account", account.Value));
    }

    /// <summary>Counts the Servers that belong to an account and are not deleted.</summary>
    public static long CountOwned(SqliteConnection connection, AccountId account)
    {
        return (long)connection.ReadValue(CountOwnedSql, ("$account", account.Value))!;
    }

    public static List<ServerNumber> ListNumbers(SqliteConnection connection)
    {
        return connection.ReadAll(ListNumbersSql, reader => new ServerNumber(reader.GetInt64(0)));
    }

    /// <summary>Deletes a Server for good, with everything on it. Its messages must already be gone.</summary>
    public static void Remove(SqliteConnection connection, ServerNumber server)
    {
        connection.Run(RemoveSql, ("$server", server.Value));
    }

    /// <summary>Returns one of the Servers that came into the archive at this time or earlier.</summary>
    public static ServerNumber? FindExpired(SqliteConnection connection, long latest)
    {
        return connection.ReadValue(FindExpiredSql, ("$latest", latest)) is long server
            ? new ServerNumber(server)
            : null;
    }

    /// <summary>Ends the time in the archive now. The rest follows in small steps.</summary>
    public static void Expire(SqliteConnection connection, ServerNumber server)
    {
        connection.Run(ExpireSql, ("$server", server.Value));
    }

    private static ServerRow ReadServer(SqliteDataReader reader)
    {
        ServerId.TryRead(reader.GetFieldValue<byte[]>(1), out ServerId id);
        return new ServerRow(
            new ServerNumber(reader.GetInt64(0)),
            id,
            Name: reader.GetString(2),
            DisplayName: reader.GetString(3),
            JoinMode: (JoinMode)reader.GetInt64(4),
            IsListed: reader.GetBoolean(5),
            Owner: new AccountId(reader.GetInt64(6)),
            SuspensionReason: reader.GetValue(7) as string,
            DeletedAt: reader.GetValue(8) as long?,
            IsDeletedByNodeAdmin: reader.GetBoolean(9));
    }
}
