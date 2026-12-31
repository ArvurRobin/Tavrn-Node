using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>The only place with SQL for the tables of the accounts.</summary>
internal static class AccountStore
{
    private const int FewestDigits = 7;
    private const int MostDigits = 9;

    private const string HasNodeAdminSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE is_node_admin = 1)";
    private const string CountSql = "SELECT COUNT(*) FROM accounts";
    private const string IsIdUsedSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE account_id = $id)";

    private const string AddAccountSql = """
        INSERT INTO accounts (account_id, username, password_hash, is_node_admin, is_waiting, created_at)
        VALUES ($id, $username, $passwordHash, $isNodeAdmin, $isWaiting, $createdAt)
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

    private const string IsNodeAdminSql = """
        SELECT EXISTS (SELECT 1 FROM accounts WHERE account_id = $id AND is_node_admin = 1)
        """;

    private const string HasUsernameSql = "SELECT EXISTS (SELECT 1 FROM accounts WHERE username = $username)";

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
