using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Events;
using Tavrn.Node.Servers.Access;
using Tavrn.Node.Storage;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>Creates Servers, and knows who may do so.</summary>
internal static class ServerCreation
{
    public const int HighestLimit = 1000;

    private const int InitialLimit = 3;
    private const string ModeKey = "server_creation_mode";
    private const string LimitKey = "servers_per_account";

    private const string IsCreatorSql = "SELECT EXISTS (SELECT 1 FROM server_creators WHERE account_id = $account)";
    private const string AddCreatorSql = "INSERT OR IGNORE INTO server_creators (account_id) VALUES ($account)";
    private const string RemoveCreatorSql = "DELETE FROM server_creators WHERE account_id = $account";

    private const string ListCreatorsSql = """
        SELECT account_id, username, is_node_admin FROM server_creators JOIN accounts USING (account_id)
        WHERE username IS NOT NULL ORDER BY username
        """;

    /// <summary>Returns who may create Servers.</summary>
    public static ServerCreationMode ReadMode(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, ModeKey);
        return stored is null ? ServerCreationMode.NodeAdmins : Enum.Parse<ServerCreationMode>(stored);
    }

    /// <summary>Returns how many Servers one account can have.</summary>
    public static int ReadLimit(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, LimitKey);
        return stored is null ? InitialLimit : int.Parse(stored, CultureInfo.InvariantCulture);
    }

    public static void Save(SqliteConnection connection, ServerCreationMode mode, int limit)
    {
        NodeSettingsTable.Write(connection, ModeKey, mode.ToString());
        NodeSettingsTable.Write(connection, LimitKey, limit.ToString(CultureInfo.InvariantCulture));
    }

    /// <returns>False if the account was already chosen.</returns>
    public static bool AddCreator(SqliteConnection connection, AccountId account)
    {
        return connection.Run(AddCreatorSql, ("$account", account.Value)) == 1;
    }

    /// <returns>False if the account was not chosen.</returns>
    public static bool RemoveCreator(SqliteConnection connection, AccountId account)
    {
        return connection.Run(RemoveCreatorSql, ("$account", account.Value)) == 1;
    }

    /// <summary>Lists the accounts that Node Admins have chosen.</summary>
    public static List<AccountIdentity> ListCreators(SqliteConnection connection)
    {
        return connection.ReadAll(
            ListCreatorsSql,
            reader => new AccountIdentity(
                new AccountId(reader.GetInt64(0)),
                reader.GetString(1),
                reader.GetBoolean(2)));
    }

    /// <summary>
    /// Tells whether the account can have one more Server. Node Admins could change the limit anyway.
    /// </summary>
    public static bool HasRoom(SqliteConnection connection, AccountId account)
    {
        return AccountStore.IsNodeAdmin(connection, account)
            || ServerStore.CountOwned(connection, account) < ReadLimit(connection);
    }

    /// <summary>Creates a Server for someone who may do so.</summary>
    /// <returns>The new Server.</returns>
    /// <exception cref="RefusedException">It is not allowed.</exception>
    public static ServerNumber Create(
        SqliteConnection connection,
        AccountId owner,
        CreateServerRequest request,
        long now)
    {
        ServerContext.Require(IsAllowed(connection, owner), ErrorCode.NotAllowed);
        ServerContext.Require(HasRoom(connection, owner), ErrorCode.TooMany);
        request.DisplayName = ServerActions.CheckIdentity(
            request.Name,
            request.DisplayName,
            request.IsListed,
            request.JoinMode);
        ServerContext.Require(!ServerStore.IsNameTaken(connection, default, request.Name), ErrorCode.NameTaken);

        ServerNumber server = ServerStore.Add(connection, ServerId.Create(), owner, request, now);
        AddFirstContent(connection, server, owner);
        ActionLogStore.Add(
            connection,
            server,
            new ActionEntry(LoggedAction.ServerCreated, owner, Subject: request.Name),
            now);
        EventLog.AddForMember(connection, EventKind.ServerChanged, server, owner);
        return server;
    }

    private static bool IsAllowed(SqliteConnection connection, AccountId account)
    {
        return ReadMode(connection) switch
        {
            ServerCreationMode.Everyone => true,
            ServerCreationMode.ChosenAccounts when connection.ReadAnswer(IsCreatorSql, ("$account", account.Value))
                => true,
            _ => AccountStore.IsNodeAdmin(connection, account),
        };
    }

    /// <summary>Gives the Server its two built-in roles, its Owner and a first channel.</summary>
    private static void AddFirstContent(SqliteConnection connection, ServerNumber server, AccountId owner)
    {
        // Admins may do everything, so their role needs no levels.
        byte[] noLevels = new byte[PermissionRules.Count];
        var admin = new RoleLayout(RandomId.Create(), RoleKind.Admin, RoleLayout.AdminRank, noLevels);
        var user = new RoleLayout(RandomId.Create(), RoleKind.User, RoleLayout.UserRank, CreateUserLevels());
        RoleStore.AddRole(connection, server, admin, name: "");
        RoleStore.AddRole(connection, server, user, name: "");
        MemberStore.Add(connection, server, owner, admin.Id);

        var channel = new Channel { ChannelId = (ulong)RandomId.Create(), Kind = ChannelKind.Text, Name = "general" };
        ChannelStore.Add(connection, server, channel);
    }

    private static byte[] CreateUserLevels()
    {
        byte[] levels = new byte[PermissionRules.Count];
        for (int i = 1; i < levels.Length; i++)
        {
            levels[i] = (byte)PermissionRules.GetUserLevel((Permission)i);
        }

        return levels;
    }
}
