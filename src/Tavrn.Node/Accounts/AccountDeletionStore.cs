using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>SQL for deleted accounts, and for finding those that nobody uses any more.</summary>
internal static class AccountDeletionStore
{
    // A test checks that these three use an index, because they look through all accounts.
    internal const string ListArchivedSql = """
        SELECT account_id FROM accounts WHERE deleted_at IS NOT NULL AND deleted_at <= $latest
        """;

    internal const string ListToWarnSql = """
        SELECT account_id, username, email FROM accounts
        WHERE username IS NOT NULL AND last_used_at <= $lastUse
            AND warned_at IS NULL AND deleted_at IS NULL AND is_waiting = 0
        ORDER BY last_used_at LIMIT $most
        """;

    internal const string ListUnusedSql = """
        SELECT account_id FROM accounts
        WHERE username IS NOT NULL AND last_used_at <= $lastUse
            AND warned_at <= $lastWarning AND deleted_at IS NULL
        """;

    // Accounts that cannot log in at the moment do not count, because they could not run the Node.
    private const string IsLastNodeAdminSql = """
        SELECT EXISTS (SELECT 1 FROM accounts WHERE account_id = $id AND is_node_admin = 1)
            AND NOT EXISTS (
                SELECT 1 FROM accounts
                WHERE is_node_admin = 1 AND account_id <> $id
                    AND suspended_at IS NULL AND deleted_at IS NULL AND password_hash IS NOT NULL)
        """;

    private const string ArchiveSql = """
        UPDATE accounts SET deleted_at = $now, deletes_messages = $deletesMessages
        WHERE account_id = $id AND deleted_at IS NULL AND username IS NOT NULL
        """;

    // Counts as a use, or an account that was deleted because nobody used it would soon be deleted again.
    private const string RestoreSql = """
        UPDATE accounts SET deleted_at = NULL, deletes_messages = 0, last_used_at = $now, warned_at = NULL
        WHERE account_id = $id AND deleted_at IS NOT NULL
        """;

    // The empty row stays, so that the number is never given out again.
    private const string EmptySql = """
        DELETE FROM authenticators WHERE account_id = $id;
        DELETE FROM backup_codes WHERE account_id = $id;
        DELETE FROM login_resets WHERE account_id = $id;
        UPDATE accounts
        SET username = NULL, password_hash = NULL, email = NULL, is_node_admin = 0, created_at = 0,
            suspended_at = NULL, suspension_reason = NULL, deleted_at = NULL, deletes_messages = 0,
            last_used_at = 0, warned_at = NULL
        WHERE account_id = $id;
        """;

    private const string SetLastUsedSql = """
        UPDATE accounts SET last_used_at = $now, warned_at = NULL WHERE account_id = $id AND username IS NOT NULL
        """;

    private const string SetWarnedSql = """
        UPDATE accounts SET warned_at = $now WHERE account_id = $id AND last_used_at <= $lastUse
        """;

    // Whoever was told an earlier time has to be told the new one, before anything is deleted.
    private const string ForgetWarningsSql = "UPDATE accounts SET warned_at = NULL WHERE warned_at IS NOT NULL";

    /// <summary>Tells whether nobody could run the Node any more without this account.</summary>
    public static bool IsLastNodeAdmin(SqliteConnection connection, AccountId account)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = IsLastNodeAdminSql;
        command.Parameters.AddWithValue("$id", account.Value);
        return (long)command.ExecuteScalar()! == 1;
    }

    /// <returns>False if there is no such account, or if it is already deleted.</returns>
    public static bool Archive(SqliteConnection connection, AccountId account, bool deletesMessages, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ArchiveSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$deletesMessages", deletesMessages ? 1 : 0);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery() == 1;
    }

    /// <returns>False if there is no such account in the archive.</returns>
    public static bool Restore(SqliteConnection connection, AccountId account, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RestoreSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery() == 1;
    }

    /// <summary>Lists the accounts that came into the archive at this time or earlier.</summary>
    public static List<AccountId> ListArchived(SqliteConnection connection, long latest)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListArchivedSql;
        command.Parameters.AddWithValue("$latest", latest);
        return ReadIds(command);
    }

    /// <summary>Removes everything about the person. Only the number of the account stays.</summary>
    public static void Empty(SqliteConnection connection, AccountId account)
    {
        SessionStore.RemoveAll(connection, account);
        ReservedUsernameStore.RemoveAll(connection, account);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = EmptySql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Remembers that the owner has used the account today.</summary>
    public static void SetLastUsed(SqliteConnection connection, AccountId account, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetLastUsedSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
    }

    /// <summary>Lists accounts without use since this time whose owners do not know yet what will happen.</summary>
    public static List<AccountOwner> ListToWarn(SqliteConnection connection, long lastUse, int most)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListToWarnSql;
        command.Parameters.AddWithValue("$lastUse", lastUse);
        command.Parameters.AddWithValue("$most", most);
        using SqliteDataReader reader = command.ExecuteReader();
        var owners = new List<AccountOwner>();
        while (reader.Read())
        {
            owners.Add(new AccountOwner(
                new AccountId(reader.GetInt64(0)),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return owners;
    }

    /// <summary>Remembers that the owner was told, unless the account was used in the meantime.</summary>
    /// <returns>How many rows changed.</returns>
    public static int SetWarned(SqliteConnection connection, AccountId account, long lastUse, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetWarnedSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$lastUse", lastUse);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery();
    }

    /// <summary>Lets the Node tell all owners again.</summary>
    public static void ForgetWarnings(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ForgetWarningsSql;
        command.ExecuteNonQuery();
    }

    /// <summary>Lists accounts without use since this time whose owners were told early enough.</summary>
    public static List<AccountId> ListUnused(SqliteConnection connection, long lastUse, long lastWarning)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListUnusedSql;
        command.Parameters.AddWithValue("$lastUse", lastUse);
        command.Parameters.AddWithValue("$lastWarning", lastWarning);
        return ReadIds(command);
    }

    private static List<AccountId> ReadIds(SqliteCommand command)
    {
        using SqliteDataReader reader = command.ExecuteReader();
        var accounts = new List<AccountId>();
        while (reader.Read())
        {
            accounts.Add(new AccountId(reader.GetInt64(0)));
        }

        return accounts;
    }
}
