using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>SQL for what Node Admins do with accounts in use: finding, suspending and resetting them.</summary>
internal static class AccountCareStore
{
    // Every username starts with the search word and continues with allowed characters, which all come before "{". This
    // way SQLite finds them through the index of the usernames, which a test checks.
    internal const string SearchSql = """
        SELECT account_id, username, created_at, is_node_admin, email IS NOT NULL, password_hash IS NOT NULL,
            suspended_at, suspension_reason, deleted_at
        FROM accounts
        WHERE username >= $word AND username < $word || '{' AND is_waiting = 0
        ORDER BY username LIMIT $most
        """;

    private const string SuspendSql = """
        UPDATE accounts SET suspended_at = $now, suspension_reason = $reason
        WHERE account_id = $id AND suspended_at IS NULL AND is_waiting = 0 AND username IS NOT NULL
        """;

    private const string LiftSuspensionSql = """
        UPDATE accounts SET suspended_at = NULL, suspension_reason = NULL
        WHERE account_id = $id AND suspended_at IS NOT NULL
        """;

    private const string IsSuspendedSql = """
        SELECT EXISTS (
            SELECT 1 FROM accounts WHERE account_id = $id AND suspended_at IS NOT NULL AND username IS NOT NULL)
        """;

    private const string FindOwnerSql = """
        SELECT account_id, username, email FROM accounts
        WHERE account_id = $id AND is_waiting = 0 AND username IS NOT NULL AND deleted_at IS NULL
        """;

    // Without suspended ones: another Node Admin has locked them out on purpose, and that one can still log in or is in
    // this list as well.
    private const string ListNodeAdminsSql = """
        SELECT account_id, username, email FROM accounts
        WHERE is_node_admin = 1 AND is_waiting = 0 AND username IS NOT NULL
            AND suspended_at IS NULL AND deleted_at IS NULL
        ORDER BY username
        """;

    private const string RemoveLoginSql = """
        UPDATE accounts SET password_hash = NULL WHERE account_id = $id;
        DELETE FROM authenticators WHERE account_id = $id;
        DELETE FROM backup_codes WHERE account_id = $id;
        """;

    private const string AddResetSql = """
        INSERT INTO login_resets (account_id, code_hash, expires_at) VALUES ($id, $codeHash, $expiresAt)
        ON CONFLICT (account_id) DO UPDATE SET code_hash = excluded.code_hash, expires_at = excluded.expires_at
        """;

    private const string FindResetSql = """
        SELECT account_id, username, email FROM login_resets JOIN accounts USING (account_id)
        WHERE code_hash = $codeHash AND expires_at > $now
        """;

    private const string RemoveResetSql = "DELETE FROM login_resets WHERE account_id = $id";
    private const string RemoveExpiredResetsSql = "DELETE FROM login_resets WHERE expires_at <= $now";

    /// <summary>Lists accounts whose name begins with a word, in the order of their names.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="word">Empty finds all. Otherwise only characters that usernames can have.</param>
    /// <param name="most">How many are listed at most.</param>
    public static List<AccountSummary> Search(SqliteConnection connection, string word, int most)
    {
        return connection.ReadAll(SearchSql, ReadSummary, ("$word", word), ("$most", most));
    }

    /// <returns>False if there is no such account in use, or if it is already suspended.</returns>
    public static bool Suspend(SqliteConnection connection, AccountId id, string reason, long now)
    {
        return connection.Run(SuspendSql, ("$id", id.Value), ("$reason", reason), ("$now", now)) == 1;
    }

    /// <returns>False if the account is not suspended.</returns>
    public static bool LiftSuspension(SqliteConnection connection, AccountId id)
    {
        return connection.Run(LiftSuspensionSql, ("$id", id.Value)) == 1;
    }

    public static bool IsSuspended(SqliteConnection connection, AccountId id)
    {
        return connection.ReadAnswer(IsSuspendedSql, ("$id", id.Value));
    }

    /// <summary>Returns the owner of an account in use, or nothing if there is no such account.</summary>
    public static AccountOwner? FindOwner(SqliteConnection connection, AccountId id)
    {
        return connection.ReadFirst(FindOwnerSql, ReadOwner, ("$id", id.Value));
    }

    /// <summary>Lists the Node Admins whose accounts are in use, also those without a login at the moment.</summary>
    public static List<AccountOwner> ListNodeAdmins(SqliteConnection connection)
    {
        return connection.ReadAll(ListNodeAdminsSql, ReadOwner);
    }

    /// <summary>
    /// Deletes the password, the second factor and all sessions, and replaces an earlier reset. Only the code lets
    /// someone into the account after that.
    /// </summary>
    public static void ResetLogin(SqliteConnection connection, AccountId id, byte[] codeHash, long expiresAt)
    {
        connection.Run(RemoveLoginSql, ("$id", id.Value));
        SessionStore.RemoveAll(connection, id);
        connection.Run(AddResetSql, ("$id", id.Value), ("$codeHash", codeHash), ("$expiresAt", expiresAt));
    }

    /// <summary>Returns whose login can be set with this code, or nothing if it is wrong or has expired.</summary>
    public static AccountOwner? FindReset(SqliteConnection connection, byte[] codeHash, long now)
    {
        return connection.ReadFirst(FindResetSql, ReadOwner, ("$codeHash", codeHash), ("$now", now));
    }

    public static void RemoveReset(SqliteConnection connection, AccountId id)
    {
        connection.Run(RemoveResetSql, ("$id", id.Value));
    }

    /// <returns>How many resets were deleted.</returns>
    public static int RemoveExpiredResets(SqliteConnection connection, long now)
    {
        return connection.Run(RemoveExpiredResetsSql, ("$now", now));
    }

    /// <summary>Reads a row with the columns account_id, username and email.</summary>
    public static AccountOwner ReadOwner(SqliteDataReader reader)
    {
        return new AccountOwner(new AccountId(reader.GetInt64(0)), reader.GetString(1), reader.GetValue(2) as string);
    }

    private static AccountSummary ReadSummary(SqliteDataReader reader)
    {
        return new AccountSummary(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetInt64(2),
            IsNodeAdmin: reader.GetBoolean(3),
            HasEmail: reader.GetBoolean(4),
            HasLogin: reader.GetBoolean(5),
            SuspendedAt: reader.GetValue(6) as long?,
            SuspensionReason: reader.GetValue(7) as string,
            DeletedAt: reader.GetValue(8) as long?);
    }
}
