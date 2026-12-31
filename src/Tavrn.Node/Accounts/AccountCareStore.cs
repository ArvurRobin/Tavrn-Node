using Microsoft.Data.Sqlite;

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

    private const string FindOwnerSql = """
        SELECT account_id, username, email FROM accounts
        WHERE account_id = $id AND is_waiting = 0 AND username IS NOT NULL AND deleted_at IS NULL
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
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SearchSql;
        command.Parameters.AddWithValue("$word", word);
        command.Parameters.AddWithValue("$most", most);
        using SqliteDataReader reader = command.ExecuteReader();
        var accounts = new List<AccountSummary>();
        while (reader.Read())
        {
            accounts.Add(new AccountSummary(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2),
                IsNodeAdmin: reader.GetInt64(3) == 1,
                HasEmail: reader.GetInt64(4) == 1,
                HasLogin: reader.GetInt64(5) == 1,
                SuspendedAt: reader.IsDBNull(6) ? null : reader.GetInt64(6),
                SuspensionReason: reader.IsDBNull(7) ? null : reader.GetString(7),
                DeletedAt: reader.IsDBNull(8) ? null : reader.GetInt64(8)));
        }

        return accounts;
    }

    /// <returns>False if there is no such account in use, or if it is already suspended.</returns>
    public static bool Suspend(SqliteConnection connection, AccountId id, string reason, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SuspendSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$reason", reason);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery() == 1;
    }

    /// <returns>False if the account is not suspended.</returns>
    public static bool LiftSuspension(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = LiftSuspensionSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return command.ExecuteNonQuery() == 1;
    }

    /// <summary>Returns the owner of an account in use, or nothing if there is no such account.</summary>
    public static AccountOwner? FindOwner(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindOwnerSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return ReadOwner(command);
    }

    /// <summary>
    /// Deletes the password, the second factor and all sessions, and replaces an earlier reset. Only the code lets
    /// someone into the account after that.
    /// </summary>
    public static void ResetLogin(SqliteConnection connection, AccountId id, byte[] codeHash, long expiresAt)
    {
        RunFor(connection, RemoveLoginSql, id);
        SessionStore.RemoveAll(connection, id);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddResetSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$codeHash", codeHash);
        command.Parameters.AddWithValue("$expiresAt", expiresAt);
        command.ExecuteNonQuery();
    }

    /// <summary>Returns whose login can be set with this code, or nothing if it is wrong or has expired.</summary>
    public static AccountOwner? FindReset(SqliteConnection connection, byte[] codeHash, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindResetSql;
        command.Parameters.AddWithValue("$codeHash", codeHash);
        command.Parameters.AddWithValue("$now", now);
        return ReadOwner(command);
    }

    public static void RemoveReset(SqliteConnection connection, AccountId id)
    {
        RunFor(connection, RemoveResetSql, id);
    }

    /// <returns>How many resets were deleted.</returns>
    public static int RemoveExpiredResets(SqliteConnection connection, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveExpiredResetsSql;
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery();
    }

    private static AccountOwner? ReadOwner(SqliteCommand command)
    {
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read()
            ? new AccountOwner(
                new AccountId(reader.GetInt64(0)),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }

    private static void RunFor(SqliteConnection connection, string sql, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.ExecuteNonQuery();
    }
}
