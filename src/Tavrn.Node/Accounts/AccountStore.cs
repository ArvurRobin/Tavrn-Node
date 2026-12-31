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
        INSERT INTO accounts (account_id, username, password_hash, is_node_admin, created_at)
        VALUES ($id, $username, $passwordHash, $isNodeAdmin, $createdAt)
        """;

    private const string AddAuthenticatorSql = """
        INSERT INTO authenticators (account_id, sealed_secret, last_used_step)
        VALUES ($id, $sealedSecret, $lastUsedStep)
        """;

    private const string AddBackupCodeSql = "INSERT INTO backup_codes (account_id, code_hash) VALUES ($id, $codeHash)";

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
            if (!IsUsed(connection, id))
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

    public static void AddAccount(
        SqliteConnection connection,
        AccountId id,
        string username,
        byte[] passwordHash,
        bool isNodeAdmin,
        long createdAt)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddAccountSql;
        command.Parameters.AddWithValue("$id", id.Value);
        command.Parameters.AddWithValue("$username", username);
        command.Parameters.AddWithValue("$passwordHash", passwordHash);
        command.Parameters.AddWithValue("$isNodeAdmin", isNodeAdmin ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", createdAt);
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

    private static bool IsUsed(SqliteConnection connection, AccountId id)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = IsIdUsedSql;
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
