using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for the members of Servers, their time-outs and bans.</summary>
/// <remarks>Members whose account is in the archive stay, but nobody sees them until the account is restored.</remarks>
internal static class MemberStore
{
    private const string IsMemberSql = """
        SELECT EXISTS (SELECT 1 FROM server_members WHERE server_number = $server AND account_id = $account)
        """;

    private const string CountSql = """
        SELECT COUNT(*) FROM server_members JOIN accounts USING (account_id)
        WHERE server_number = $server AND deleted_at IS NULL
        """;

    private const string CountJoinedSql = "SELECT COUNT(*) FROM server_members WHERE account_id = $account";

    private const string AddSql = """
        INSERT INTO server_members (server_number, account_id, role_id) VALUES ($server, $account, $role)
        """;

    // What was allowed only to this member must not come back when the person joins again.
    private const string RemoveSql = """
        DELETE FROM server_invites WHERE server_number = $server AND created_by = $account;
        DELETE FROM channel_levels WHERE server_number = $server AND target_kind = 3 AND target_id = $account;
        DELETE FROM server_members WHERE server_number = $server AND account_id = $account;
        """;

    private const string SetRoleSql = """
        UPDATE server_members SET role_id = $role WHERE server_number = $server AND account_id = $account
        """;

    private const string AddToGroupSql = """
        INSERT OR IGNORE INTO group_members (server_number, account_id, group_id) VALUES ($server, $account, $group)
        """;

    private const string RemoveFromGroupSql = """
        DELETE FROM group_members WHERE server_number = $server AND account_id = $account AND group_id = $group
        """;

    private const string Columns = """
        SELECT members.account_id, accounts.username, members.role_id, COALESCE(time_outs.ends_at, 0), (
            SELECT group_concat(group_id, ' ') FROM group_members
            WHERE group_members.server_number = members.server_number
                AND group_members.account_id = members.account_id)
        FROM server_members AS members
        JOIN accounts ON accounts.account_id = members.account_id
        LEFT JOIN server_time_outs AS time_outs ON time_outs.server_number = members.server_number
            AND time_outs.account_id = members.account_id AND time_outs.ends_at > $now
        WHERE members.server_number = $server AND accounts.deleted_at IS NULL
        """;

    private const string FindSql = $"{Columns} AND members.account_id = $account";

    private const string ListSql =
        $"{Columns} AND members.account_id > $after ORDER BY members.account_id LIMIT $most";

    private const string ListIdsSql = "SELECT account_id FROM server_members WHERE server_number = $server";
    private const string ListServersSql = "SELECT server_number FROM server_members WHERE account_id = $account";

    private const string FindTimeOutSql = """
        SELECT reason, ends_at FROM server_time_outs
        WHERE server_number = $server AND account_id = $account AND ends_at > $now
        """;

    private const string SetTimeOutSql = """
        INSERT INTO server_time_outs (server_number, account_id, reason, ends_at)
        VALUES ($server, $account, $reason, $endsAt)
        ON CONFLICT (server_number, account_id) DO UPDATE SET reason = excluded.reason, ends_at = excluded.ends_at
        """;

    private const string EndTimeOutSql = """
        DELETE FROM server_time_outs WHERE server_number = $server AND account_id = $account AND ends_at > $now
        """;

    private const string RemoveOldTimeOutsSql = "DELETE FROM server_time_outs WHERE ends_at <= $now";

    private const string FindBanSql = """
        SELECT reason FROM server_bans WHERE server_number = $server AND account_id = $account
        """;

    private const string BanSql = """
        INSERT INTO server_bans (server_number, account_id, reason, banned_at)
        VALUES ($server, $account, $reason, $now)
        """;

    private const string LiftBanSql = "DELETE FROM server_bans WHERE server_number = $server AND account_id = $account";

    private const string ListBansSql = """
        SELECT account_id, COALESCE(username, ''), reason, banned_at FROM server_bans JOIN accounts USING (account_id)
        WHERE server_number = $server ORDER BY banned_at DESC LIMIT $most
        """;

    private const string ForgetAccountSql = """
        DELETE FROM server_invites WHERE created_by = $account;
        DELETE FROM server_applications WHERE account_id = $account;
        DELETE FROM server_bans WHERE account_id = $account;
        DELETE FROM server_time_outs WHERE account_id = $account;
        DELETE FROM channel_levels WHERE target_kind = 3 AND target_id = $account
            AND server_number IN (SELECT server_number FROM server_members WHERE account_id = $account);
        DELETE FROM server_members WHERE account_id = $account;
        DELETE FROM server_creators WHERE account_id = $account;
        """;

    public static bool IsMember(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.ReadAnswer(IsMemberSql, ("$server", server.Value), ("$account", account.Value));
    }

    public static uint Count(SqliteConnection connection, ServerNumber server)
    {
        return (uint)(long)connection.ReadValue(CountSql, ("$server", server.Value))!;
    }

    /// <summary>Counts the Servers that an account has joined.</summary>
    public static long CountJoined(SqliteConnection connection, AccountId account)
    {
        return (long)connection.ReadValue(CountJoinedSql, ("$account", account.Value))!;
    }

    public static void Add(SqliteConnection connection, ServerNumber server, AccountId account, long role)
    {
        connection.Run(AddSql, ("$server", server.Value), ("$account", account.Value), ("$role", role));
    }

    /// <summary>Removes the member with its groups, its invitations and the channel rules made for it.</summary>
    public static void Remove(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        connection.Run(RemoveSql, ("$server", server.Value), ("$account", account.Value));
    }

    public static void SetRole(SqliteConnection connection, ServerNumber server, AccountId account, long role)
    {
        connection.Run(SetRoleSql, ("$server", server.Value), ("$account", account.Value), ("$role", role));
    }

    /// <returns>False if the member was already in the group.</returns>
    public static bool AddToGroup(SqliteConnection connection, ServerNumber server, AccountId account, long group)
    {
        return connection.Run(
            AddToGroupSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$group", group)) == 1;
    }

    /// <returns>False if the member was not in the group.</returns>
    public static bool RemoveFromGroup(SqliteConnection connection, ServerNumber server, AccountId account, long group)
    {
        return connection.Run(
            RemoveFromGroupSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$group", group)) == 1;
    }

    /// <summary>Returns the member as others see it.</summary>
    public static Member? Find(SqliteConnection connection, ServerNumber server, AccountId account, long now)
    {
        return connection.ReadFirst(
            FindSql,
            ReadMember,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$now", now));
    }

    public static List<Member> List(SqliteConnection connection, ServerNumber server, long after, int most, long now)
    {
        return connection.ReadAll(
            ListSql,
            ReadMember,
            ("$server", server.Value),
            ("$after", after),
            ("$most", most),
            ("$now", now));
    }

    public static List<AccountId> ListIds(SqliteConnection connection, ServerNumber server)
    {
        return connection.ReadAll(ListIdsSql, reader => new AccountId(reader.GetInt64(0)), ("$server", server.Value));
    }

    /// <summary>Lists the Servers that an account has joined, also deleted and suspended ones.</summary>
    public static List<ServerNumber> ListServers(SqliteConnection connection, AccountId account)
    {
        return connection.ReadAll(
            ListServersSql,
            reader => new ServerNumber(reader.GetInt64(0)),
            ("$account", account.Value));
    }

    /// <summary>Returns the time-out that holds at the moment, or nothing.</summary>
    public static TimeOut? FindTimeOut(SqliteConnection connection, ServerNumber server, AccountId account, long now)
    {
        return connection.ReadFirst(
            FindTimeOutSql,
            reader => new TimeOut(reader.GetString(0), reader.GetInt64(1)),
            ("$server", server.Value),
            ("$account", account.Value),
            ("$now", now));
    }

    public static void SetTimeOut(SqliteConnection connection, ServerNumber server, AccountId account, TimeOut timeOut)
    {
        connection.Run(
            SetTimeOutSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$reason", timeOut.Reason),
            ("$endsAt", timeOut.EndsAt));
    }

    /// <returns>False if there was no time-out.</returns>
    public static bool EndTimeOut(SqliteConnection connection, ServerNumber server, AccountId account, long now)
    {
        return connection.Run(
            EndTimeOutSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$now", now)) == 1;
    }

    public static int RemoveOldTimeOuts(SqliteConnection connection, long now)
    {
        return connection.Run(RemoveOldTimeOutsSql, ("$now", now));
    }

    /// <summary>Returns why the account is banned, or nothing if it is not.</summary>
    public static string? FindBan(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return (string?)connection.ReadValue(FindBanSql, ("$server", server.Value), ("$account", account.Value));
    }

    public static void Ban(SqliteConnection connection, ServerNumber server, AccountId account, string reason, long now)
    {
        connection.Run(
            BanSql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$reason", reason),
            ("$now", now));
    }

    /// <returns>False if the account was not banned.</returns>
    public static bool LiftBan(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.Run(LiftBanSql, ("$server", server.Value), ("$account", account.Value)) == 1;
    }

    public static List<Ban> ListBans(SqliteConnection connection, ServerNumber server, int most)
    {
        return connection.ReadAll(ListBansSql, ReadBan, ("$server", server.Value), ("$most", most));
    }

    /// <summary>
    /// Removes an account from all Servers, with everything they know about it except for their logs.
    /// </summary>
    public static void ForgetAccount(SqliteConnection connection, AccountId account)
    {
        connection.Run(ForgetAccountSql, ("$account", account.Value));
    }

    private static Member ReadMember(SqliteDataReader reader)
    {
        var member = new Member
        {
            AccountId = (ulong)reader.GetInt64(0),
            Username = reader.GetString(1),
            RoleId = (ulong)reader.GetInt64(2),
            TimedOutUntilMs = (ulong)reader.GetInt64(3),
        };
        if (reader.GetValue(4) is string groups)
        {
            member.GroupIds.AddRange(groups.Split(' ').Select(ulong.Parse));
        }

        return member;
    }

    private static Ban ReadBan(SqliteDataReader reader)
    {
        return new Ban
        {
            AccountId = (ulong)reader.GetInt64(0),
            Username = reader.GetString(1),
            Reason = reader.GetString(2),
            BannedAtMs = (ulong)reader.GetInt64(3),
        };
    }
}
