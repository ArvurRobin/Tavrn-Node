using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for invitations to Servers and for applications.</summary>
internal static class JoinStore
{
    private const string AddInviteSql = """
        INSERT INTO server_invites (server_number, invite_id, code_hash, created_by, expires_at, uses_left)
        VALUES ($server, $invite, $codeHash, $account, $expiresAt, $usesLeft)
        """;

    private const string ReplaceCodeSql = """
        UPDATE server_invites SET code_hash = $codeHash WHERE server_number = $server AND invite_id = $invite
        """;

    // This is the way from a code to its Server, so it cannot name the Server itself.
    private const string FindInviteSql = """
        SELECT server_number, invite_id FROM server_invites WHERE code_hash = $codeHash AND expires_at > $now
        """;

    private const string UseInviteSql = """
        UPDATE server_invites SET uses_left = uses_left - 1 WHERE server_number = $server AND invite_id = $invite;
        DELETE FROM server_invites WHERE server_number = $server AND invite_id = $invite AND uses_left <= 0;
        """;

    private const string CountInvitesSql = "SELECT COUNT(*) FROM server_invites WHERE server_number = $server";

    private const string ListInvitesSql = """
        SELECT invite_id, created_by, expires_at, uses_left FROM server_invites
        WHERE server_number = $server AND expires_at > $now ORDER BY expires_at
        """;

    private const string FindCreatorSql = """
        SELECT created_by FROM server_invites WHERE server_number = $server AND invite_id = $invite
        """;

    private const string RemoveInviteSql = """
        DELETE FROM server_invites WHERE server_number = $server AND invite_id = $invite
        """;

    private const string RemoveOldInvitesSql = "DELETE FROM server_invites WHERE expires_at <= $now";

    private const string ApplySql = """
        INSERT INTO server_applications (server_number, account_id, message, created_at)
        VALUES ($server, $account, $message, $now)
        ON CONFLICT (server_number, account_id) DO UPDATE SET message = excluded.message
        """;

    private const string HasAppliedSql = """
        SELECT EXISTS (SELECT 1 FROM server_applications WHERE server_number = $server AND account_id = $account)
        """;

    private const string CountApplicationsSql = """
        SELECT COUNT(*) FROM server_applications WHERE server_number = $server
        """;

    private const string ListApplicationsSql = """
        SELECT account_id, username, message, server_applications.created_at
        FROM server_applications JOIN accounts USING (account_id)
        WHERE server_number = $server AND accounts.deleted_at IS NULL
        ORDER BY server_applications.created_at
        """;

    private const string RemoveApplicationSql = """
        DELETE FROM server_applications WHERE server_number = $server AND account_id = $account
        """;

    private const string RemoveOldApplicationsSql = "DELETE FROM server_applications WHERE created_at <= $latest";

    public static void AddInvite(
        SqliteConnection connection,
        ServerNumber server,
        Invite invite,
        byte[] codeHash)
    {
        connection.Run(
            AddInviteSql,
            ("$server", server.Value),
            ("$invite", (long)invite.InviteId),
            ("$codeHash", codeHash),
            ("$account", (long)invite.CreatedBy),
            ("$expiresAt", (long)invite.ExpiresAtMs),
            ("$usesLeft", invite.HasUsesLeft ? (long)invite.UsesLeft : null));
    }

    /// <summary>Gives an invitation another code. The old one becomes worthless.</summary>
    /// <returns>False if the invitation no longer exists.</returns>
    public static bool ReplaceCode(SqliteConnection connection, ServerNumber server, long invite, byte[] codeHash)
    {
        return connection.Run(
            ReplaceCodeSql,
            ("$server", server.Value),
            ("$invite", invite),
            ("$codeHash", codeHash)) == 1;
    }

    /// <summary>Returns the invitation with this code and its Server, or nothing if it is wrong, used or old.</summary>
    public static FoundInvite? FindInvite(SqliteConnection connection, byte[] codeHash, long now)
    {
        return connection.ReadFirst(
            FindInviteSql,
            reader => new FoundInvite(new ServerNumber(reader.GetInt64(0)), reader.GetInt64(1)),
            ("$codeHash", codeHash),
            ("$now", now));
    }

    /// <summary>Counts one use, and deletes the invitation after the last one.</summary>
    public static void UseInvite(SqliteConnection connection, ServerNumber server, long invite)
    {
        connection.Run(UseInviteSql, ("$server", server.Value), ("$invite", invite));
    }

    public static long CountInvites(SqliteConnection connection, ServerNumber server)
    {
        return (long)connection.ReadValue(CountInvitesSql, ("$server", server.Value))!;
    }

    public static List<Invite> ListInvites(SqliteConnection connection, ServerNumber server, long now)
    {
        return connection.ReadAll(ListInvitesSql, ReadInvite, ("$server", server.Value), ("$now", now));
    }

    /// <summary>Returns who has created an invitation, or nothing if it does not exist.</summary>
    public static AccountId? FindCreator(SqliteConnection connection, ServerNumber server, long invite)
    {
        return connection.ReadValue(FindCreatorSql, ("$server", server.Value), ("$invite", invite)) is long account
            ? new AccountId(account)
            : null;
    }

    public static void RemoveInvite(SqliteConnection connection, ServerNumber server, long invite)
    {
        connection.Run(RemoveInviteSql, ("$server", server.Value), ("$invite", invite));
    }

    public static int RemoveOldInvites(SqliteConnection connection, long now)
    {
        return connection.Run(RemoveOldInvitesSql, ("$now", now));
    }

    /// <summary>Adds an application, or replaces the message of an earlier one.</summary>
    public static void Apply(
        SqliteConnection connection,
        ServerNumber server,
        AccountId account,
        string message,
        long now)
    {
        connection.Run(
            ApplySql,
            ("$server", server.Value),
            ("$account", account.Value),
            ("$message", message),
            ("$now", now));
    }

    public static bool HasApplied(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.ReadAnswer(HasAppliedSql, ("$server", server.Value), ("$account", account.Value));
    }

    public static long CountApplications(SqliteConnection connection, ServerNumber server)
    {
        return (long)connection.ReadValue(CountApplicationsSql, ("$server", server.Value))!;
    }

    /// <summary>Lists the applications, the oldest first.</summary>
    public static List<Application> ListApplications(SqliteConnection connection, ServerNumber server)
    {
        return connection.ReadAll(ListApplicationsSql, ReadApplication, ("$server", server.Value));
    }

    /// <returns>False if there was none.</returns>
    public static bool RemoveApplication(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        return connection.Run(RemoveApplicationSql, ("$server", server.Value), ("$account", account.Value)) == 1;
    }

    /// <summary>Deletes the applications from this time or earlier that nobody has answered.</summary>
    public static int RemoveOldApplications(SqliteConnection connection, long latest)
    {
        return connection.Run(RemoveOldApplicationsSql, ("$latest", latest));
    }

    private static Invite ReadInvite(SqliteDataReader reader)
    {
        var invite = new Invite
        {
            InviteId = (ulong)reader.GetInt64(0),
            CreatedBy = (ulong)reader.GetInt64(1),
            ExpiresAtMs = (ulong)reader.GetInt64(2),
        };
        if (reader.GetValue(3) is long usesLeft)
        {
            invite.UsesLeft = (uint)usesLeft;
        }

        return invite;
    }

    private static Application ReadApplication(SqliteDataReader reader)
    {
        return new Application
        {
            AccountId = (ulong)reader.GetInt64(0),
            Username = reader.GetString(1),
            Message = reader.GetString(2),
            CreatedAtMs = (ulong)reader.GetInt64(3),
        };
    }
}
