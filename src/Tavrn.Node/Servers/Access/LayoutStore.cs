using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>SQL that reads everything the permission check needs.</summary>
internal static class LayoutStore
{
    private const string ReadVersionSql = "SELECT access_version FROM servers WHERE server_number = $server";

    private const string RaiseVersionSql = """
        UPDATE servers SET access_version = access_version + 1 WHERE server_number = $server RETURNING access_version
        """;

    private const string ReadRolesSql = "SELECT role_id, kind, rank FROM roles WHERE server_number = $server";
    private const string ReadGroupsSql = "SELECT group_id FROM groups WHERE server_number = $server";
    private const string ReadChannelsSql = "SELECT channel_id, kind FROM channels WHERE server_number = $server";

    private const string ReadRoleLevelsSql = """
        SELECT role_id, permission, level FROM role_levels WHERE server_number = $server
        """;

    private const string ReadGroupLevelsSql = """
        SELECT group_id, permission, level FROM group_levels WHERE server_number = $server
        """;

    private const string ReadChannelLevelsSql = """
        SELECT channel_id, target_kind, target_id, permission, level FROM channel_levels WHERE server_number = $server
        """;

    private const string FindMemberSql = """
        SELECT members.role_id, servers.owner_id = members.account_id, COALESCE(time_outs.ends_at, 0)
        FROM server_members AS members
        JOIN servers ON servers.server_number = members.server_number
        LEFT JOIN server_time_outs AS time_outs
            ON time_outs.server_number = members.server_number AND time_outs.account_id = members.account_id
        WHERE members.server_number = $server AND members.account_id = $account
        """;

    private const string ReadGroupsOfSql = """
        SELECT group_id FROM group_members WHERE server_number = $server AND account_id = $account ORDER BY group_id
        """;

    /// <summary>Returns the number of the newest change of permissions, or 0 if there is no such Server.</summary>
    public static long ReadVersion(SqliteConnection connection, ServerNumber server)
    {
        return connection.ReadValue(ReadVersionSql, ("$server", server.Value)) as long? ?? 0;
    }

    /// <returns>The new version.</returns>
    public static long RaiseVersion(SqliteConnection connection, ServerNumber server)
    {
        return (long)connection.ReadValue(RaiseVersionSql, ("$server", server.Value))!;
    }

    public static ServerLayout Read(SqliteConnection connection, ServerNumber server)
    {
        return new ServerLayout(
            ReadRoles(connection, server),
            ReadGroups(connection, server),
            ReadChannels(connection, server),
            ReadRules(connection, server));
    }

    /// <summary>Returns the member, or nothing if the account is none.</summary>
    public static MemberRow? FindMember(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.ReadFirst(
            FindMemberSql,
            reader => new MemberRow(reader.GetInt64(0), reader.GetBoolean(1), reader.GetInt64(2)),
            ("$server", server.Value),
            ("$account", account.Value));
    }

    /// <summary>Returns the groups of a member, in an order that is always the same.</summary>
    public static List<long> ReadGroupsOf(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.ReadAll(
            ReadGroupsOfSql,
            reader => reader.GetInt64(0),
            ("$server", server.Value),
            ("$account", account.Value));
    }

    private static Dictionary<long, RoleLayout> ReadRoles(SqliteConnection connection, ServerNumber server)
    {
        var roles = connection.ReadAll(ReadRolesSql, ReadRole, ("$server", server.Value)).ToDictionary(role => role.Id);
        connection.ReadAll(
            ReadRoleLevelsSql,
            reader => roles[reader.GetInt64(0)].Levels[reader.GetInt32(1)] = reader.GetByte(2),
            ("$server", server.Value));
        foreach (RoleLayout role in roles.Values.Where(role => role.IsAdmin))
        {
            Levels.Highest.CopyTo(role.Levels);
        }

        return roles;
    }

    private static RoleLayout ReadRole(SqliteDataReader reader)
    {
        return new RoleLayout(
            reader.GetInt64(0),
            (RoleKind)reader.GetInt64(1),
            reader.GetInt64(2),
            new byte[PermissionRules.Count]);
    }

    private static Dictionary<long, byte[]> ReadGroups(SqliteConnection connection, ServerNumber server)
    {
        var groups = connection.ReadAll(ReadGroupsSql, reader => reader.GetInt64(0), ("$server", server.Value))
            .ToDictionary(group => group, _ => new byte[PermissionRules.Count]);
        connection.ReadAll(
            ReadGroupLevelsSql,
            reader => groups[reader.GetInt64(0)][reader.GetInt32(1)] = reader.GetByte(2),
            ("$server", server.Value));
        return groups;
    }

    private static SortedList<long, bool> ReadChannels(SqliteConnection connection, ServerNumber server)
    {
        var channels = new SortedList<long, bool>();
        connection.ReadAll(
            ReadChannelsSql,
            reader => channels[reader.GetInt64(0)] = (ChannelKind)reader.GetInt64(1) == ChannelKind.Voice,
            ("$server", server.Value));
        return channels;
    }

    private static Dictionary<(long Channel, RuleTarget Target), byte[]> ReadRules(
        SqliteConnection connection,
        ServerNumber server)
    {
        var rules = new Dictionary<(long Channel, RuleTarget Target), byte[]>();
        connection.ReadAll(ReadChannelLevelsSql, AddLevel, ("$server", server.Value));
        return rules;

        bool AddLevel(SqliteDataReader reader)
        {
            (long, RuleTarget) key =
                (reader.GetInt64(0), new RuleTarget((RuleTargetKind)reader.GetInt64(1), reader.GetInt64(2)));
            if (!rules.TryGetValue(key, out byte[]? levels))
            {
                levels = new byte[PermissionRules.ChannelCount];
                levels.AsSpan(1).Fill(Levels.NotSet);
                rules.Add(key, levels);
            }

            levels[reader.GetInt32(3)] = reader.GetByte(4);
            return true;
        }
    }
}
