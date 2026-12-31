using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>
/// SQL for the accounts and their logins. <see cref="AccountCareStore"/>, <see cref="AccountDeletionStore"/> and
/// <see cref="AccountEmailStore"/> have the rest of it.
/// </summary>
internal static class AccountStore
{
    private const int FewestDigits = 7;
    private const int MostDigits = 9;

    private const string HasNodeAdminSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE is_node_admin = 1)";
    private const string CountSql = "SELECT COUNT(*) FROM accounts";
    private const string IsIdUsedSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE account_id = $id)";

    private const string AddAccountSql = """
        INSERT INTO accounts
            (account_id, username, password_hash, is_node_admin, is_waiting, created_at, last_used_at)
        VALUES ($id, $username, $passwordHash, $isNodeAdmin, $isWaiting, $createdAt, $createdAt)
        """;

    private const string AddAuthenticatorSql = """
        INSERT INTO authenticators (account_id, sealed_secret, last_used_step)
        VALUES ($id, $sealedSecret, $lastUsedStep)
        """;

    private const string AddBackupCodeSql = "INSERT INTO backup_codes (account_id, code_hash) VALUES ($id, $codeHash)";

    private const string ApproveSql = "UPDATE accounts SET is_waiting = 0 WHERE account_id = $id AND is_waiting = 1";

    private const string RemoveWaitingSql = """
        DELETE FROM backup_codes
        WHERE account_id = (SELECT account_id FROM accounts WHERE account_id = $id AND is_waiting = 1);
        DELETE FROM authenticators
        WHERE account_id = (SELECT account_id FROM accounts WHERE account_id = $id AND is_waiting = 1);
        DELETE FROM accounts WHERE account_id = $id AND is_waiting = 1 RETURNING account_id;
        """;

    // Only those who can log in. Otherwise two Node Admins who suspend each other at the same moment would both
    // succeed, and nobody could run the Node any more.
    private const string IsNodeAdminSql = """
        SELECT EXISTS (
            SELECT 1 FROM accounts
            WHERE account_id = $id AND is_node_admin = 1
                AND suspended_at IS NULL AND deleted_at IS NULL AND password_hash IS NOT NULL)
        """;

    private const string HasUsernameSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE username = $username)";

    private const string ReadUsernameSql = "SELECT username FROM accounts WHERE account_id = $id";
    private const string SetUsernameSql = "UPDATE accounts SET username = $username WHERE account_id = $id";

    private const string FindLoginSql = """
        SELECT account_id, password_hash, is_waiting, suspension_reason, deleted_at FROM accounts
        WHERE username = $username AND password_hash IS NOT NULL
        """;

    private const string ReadAuthenticatorSql = """
        SELECT sealed_secret, last_used_step FROM authenticators WHERE account_id = $id
        """;

    private const string SetLastUsedStepSql = """
        UPDATE authenticators SET last_used_step = $step WHERE account_id = $id
        """;

    private const string RemoveAuthenticatorSql = "DELETE FROM authenticators WHERE account_id = $id";

    private const string UseBackupCodeSql = """
        DELETE FROM backup_codes WHERE account_id = $id AND code_hash = $codeHash
        """;

    private const string HasBackupCodeSql = """
        SELECT EXISTS (SELECT 1 FROM backup_codes WHERE account_id = $id AND code_hash = $codeHash)
        """;

    private const string RemoveBackupCodesSql = "DELETE FROM backup_codes WHERE account_id = $id";
    private const string CountBackupCodesSql = "SELECT COUNT(*) FROM backup_codes WHERE account_id = $id";
    private const string SetPasswordSql = "UPDATE accounts SET password_hash = $passwordHash WHERE account_id = $id";

    private const string ListWaitingSql = """
        SELECT account_id, username, created_at FROM accounts WHERE is_waiting = 1 ORDER BY created_at LIMIT $most
        """;

    public static bool HasNodeAdmin(SqliteConnection connection)
    {
        return ReadNumber(connection, HasNodeAdminSql) == 1;
    }

    /// <summary>
    /// Returns a random number that no account has or had. It must be used within the same change.
    /// </summary>
    /// <remarks>Random numbers reveal neither how many accounts there are nor who joined first.</remarks>
    public static AccountId ChooseId(SqliteConnection connection)
    {
        int digits = ChooseDigits(ReadNumber(connection, CountSql));
        int lowest = (int)Math.Pow(10, digits - 1);
        while (true)
        {
            // At most half of the numbers are used, so this rarely needs more than one or two rounds.
            var id = new AccountId(RandomNumberGenerator.GetInt32(lowest, lowest * 10));
            if (!IsTrue(connection, IsIdUsedSql, id))
            {
                return id;
            }
        }
    }

    /// <summary>Numbers get one more digit once half of the shorter ones are used.</summary>
    public static int ChooseDigits(long accountCount)
    {
        int digits = FewestDigits;
        long available = 9_000_000;
        while (accountCount >= available / 2 && digits < MostDigits)
        {
            digits++;
            available *= 10;
        }

        return digits;
    }

    /// <summary>Tells whether this account can run the Node at the moment.</summary>
    public static bool IsNodeAdmin(SqliteConnection connection, AccountId id)
    {
        return IsTrue(connection, IsNodeAdminSql, id);
    }

    /// <summary>Tells whether an account has this username. Upper and lower case count as the same.</summary>
    public static bool HasUsername(SqliteConnection connection, string username)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = HasUsernameSql;
        command.Parameters.AddWithValue("$username", username);
        return (long)command.ExecuteScalar()! == 1;
    }

    /// <param name="connection">Any connection.</param>
    /// <param name="id">An account that is not emptied yet.</param>
    public static string ReadUsername(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ReadUsernameSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return (string)command.ExecuteScalar()!;
    }

    /// <summary>Only for <see cref="Usernames"/>, which checks the name and reserves the old one.</summary>
    public static void SetUsername(SqliteConnection connection, AccountId id, string username)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetUsernameSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$username", username);
        command.ExecuteNonQuery();
    }

    public static void AddAccount(SqliteConnection connection, AccountRow account)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddAccountSql;
        command.Parameters.AddWithValue("$id", account.Id.Value);
        command.Parameters.AddWithValue("$username", account.Username);
        command.Parameters.AddWithValue("$passwordHash", account.PasswordHash);
        command.Parameters.AddWithValue("$isNodeAdmin", account.IsNodeAdmin ? 1 : 0);
        command.Parameters.AddWithValue("$isWaiting", account.IsWaiting ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", account.CreatedAt);
        command.ExecuteNonQuery();
    }

    public static void AddAuthenticator(
        SqliteConnection connection,
        AccountId id,
        byte[] sealedSecret,
        long lastUsedStep)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddAuthenticatorSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$sealedSecret", sealedSecret);
        command.Parameters.AddWithValue("$lastUsedStep", lastUsedStep);
        command.ExecuteNonQuery();
    }

    public static void AddBackupCode(SqliteConnection connection, AccountId id, byte[] codeHash)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddBackupCodeSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$codeHash", codeHash);
        command.ExecuteNonQuery();
    }

    /// <returns>False if no such account waits for approval.</returns>
    public static bool Approve(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ApproveSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return command.ExecuteNonQuery() == 1;
    }

    /// <summary>Deletes an account nobody has used yet, so its number may be given out again.</summary>
    /// <returns>False if no such account waits for approval.</returns>
    public static bool RemoveWaiting(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveWaitingSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return command.ExecuteScalar() is not null;
    }

    /// <summary>Returns what is needed to check a login, or nothing if nobody has this username.</summary>
    public static LoginRow? FindLogin(SqliteConnection connection, string username)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindLoginSql;
        command.Parameters.AddWithValue("$username", username);
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read()
            ? new LoginRow(
                new AccountId(reader.GetInt64(0)),
                reader.GetFieldValue<byte[]>(1),
                reader.GetInt64(2) == 1,
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt64(4))
            : null;
    }

    public static AuthenticatorRow? ReadAuthenticator(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ReadAuthenticatorSql;
        command.Parameters.AddWithValue("$id", id.Value);
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read() ? new AuthenticatorRow(reader.GetFieldValue<byte[]>(0), reader.GetInt64(1)) : null;
    }

    public static void SetLastUsedStep(SqliteConnection connection, AccountId id, long step)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetLastUsedStepSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$step", step);
        command.ExecuteNonQuery();
    }

    public static void RemoveAuthenticator(SqliteConnection connection, AccountId id)
    {
        RunFor(connection, RemoveAuthenticatorSql, id);
    }

    /// <summary>Uses up a backup code.</summary>
    /// <returns>False if the account has no such code, or not any more.</returns>
    public static bool UseBackupCode(SqliteConnection connection, AccountId id, byte[] codeHash)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = UseBackupCodeSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$codeHash", codeHash);
        return command.ExecuteNonQuery() == 1;
    }

    public static bool HasBackupCode(SqliteConnection connection, AccountId id, byte[] codeHash)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = HasBackupCodeSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$codeHash", codeHash);
        return (long)command.ExecuteScalar()! == 1;
    }

    public static void RemoveBackupCodes(SqliteConnection connection, AccountId id)
    {
        RunFor(connection, RemoveBackupCodesSql, id);
    }

    public static long CountBackupCodes(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = CountBackupCodesSql;
        command.Parameters.AddWithValue("$id", id.Value);
        return (long)command.ExecuteScalar()!;
    }

    public static void SetPassword(SqliteConnection connection, AccountId id, byte[] passwordHash)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetPasswordSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$passwordHash", passwordHash);
        command.ExecuteNonQuery();
    }

    /// <summary>Lists the accounts that wait for approval, the oldest first.</summary>
    public static List<WaitingAccount> ListWaiting(SqliteConnection connection, int most)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListWaitingSql;
        command.Parameters.AddWithValue("$most", most);
        using SqliteDataReader reader = command.ExecuteReader();
        var accounts = new List<WaitingAccount>();
        while (reader.Read())
        {
            accounts.Add(new WaitingAccount(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)));
        }

        return accounts;
    }

    private static void RunFor(SqliteConnection connection, string sql, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.ExecuteNonQuery();
    }

    private static bool IsTrue(SqliteConnection connection, string sql, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id.Value);
        return (long)command.ExecuteScalar()! == 1;
    }

    private static long ReadNumber(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }
}
