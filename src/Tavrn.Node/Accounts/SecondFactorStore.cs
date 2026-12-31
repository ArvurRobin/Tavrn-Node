using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>SQL for the second factor of an account: its authenticator app and its backup codes.</summary>
internal static class SecondFactorStore
{
    private const string AddAuthenticatorSql = """
        INSERT INTO authenticators (account_id, sealed_secret, last_used_step)
        VALUES ($id, $sealedSecret, $lastUsedStep)
        """;

    private const string ReadAuthenticatorSql = """
        SELECT sealed_secret, last_used_step FROM authenticators WHERE account_id = $id
        """;

    private const string SetLastUsedStepSql = """
        UPDATE authenticators SET last_used_step = $step WHERE account_id = $id
        """;

    private const string RemoveAuthenticatorSql = "DELETE FROM authenticators WHERE account_id = $id";

    private const string AddBackupCodeSql = "INSERT INTO backup_codes (account_id, code_hash) VALUES ($id, $codeHash)";

    private const string UseBackupCodeSql = """
        DELETE FROM backup_codes WHERE account_id = $id AND code_hash = $codeHash
        """;

    private const string HasBackupCodeSql = """
        SELECT EXISTS (SELECT 1 FROM backup_codes WHERE account_id = $id AND code_hash = $codeHash)
        """;

    private const string RemoveBackupCodesSql = "DELETE FROM backup_codes WHERE account_id = $id";
    private const string CountBackupCodesSql = "SELECT COUNT(*) FROM backup_codes WHERE account_id = $id";

    public static void AddAuthenticator(
        SqliteConnection connection,
        AccountId id,
        byte[] sealedSecret,
        long lastUsedStep)
    {
        connection.Run(
            AddAuthenticatorSql,
            ("$id", id.Value),
            ("$sealedSecret", sealedSecret),
            ("$lastUsedStep", lastUsedStep));
    }

    public static AuthenticatorRow? ReadAuthenticator(SqliteConnection connection, AccountId id)
    {
        return connection.ReadFirst(
            ReadAuthenticatorSql,
            reader => new AuthenticatorRow(reader.GetFieldValue<byte[]>(0), reader.GetInt64(1)),
            ("$id", id.Value));
    }

    public static void SetLastUsedStep(SqliteConnection connection, AccountId id, long step)
    {
        connection.Run(SetLastUsedStepSql, ("$id", id.Value), ("$step", step));
    }

    public static void RemoveAuthenticator(SqliteConnection connection, AccountId id)
    {
        connection.Run(RemoveAuthenticatorSql, ("$id", id.Value));
    }

    /// <summary>Stores only the hashes of the codes.</summary>
    public static void AddBackupCodes(SqliteConnection connection, AccountId id, IReadOnlyList<OneTimeCode> codes)
    {
        foreach (OneTimeCode code in codes)
        {
            connection.Run(AddBackupCodeSql, ("$id", id.Value), ("$codeHash", code.Hash()));
        }
    }

    /// <summary>Uses up a backup code.</summary>
    /// <returns>False if the account has no such code, or not any more.</returns>
    public static bool UseBackupCode(SqliteConnection connection, AccountId id, OneTimeCode code)
    {
        return connection.Run(UseBackupCodeSql, ("$id", id.Value), ("$codeHash", code.Hash())) == 1;
    }

    public static bool HasBackupCode(SqliteConnection connection, AccountId id, OneTimeCode code)
    {
        return connection.ReadAnswer(HasBackupCodeSql, ("$id", id.Value), ("$codeHash", code.Hash()));
    }

    public static void RemoveBackupCodes(SqliteConnection connection, AccountId id)
    {
        connection.Run(RemoveBackupCodesSql, ("$id", id.Value));
    }

    public static long CountBackupCodes(SqliteConnection connection, AccountId id)
    {
        return (long)connection.ReadValue(CountBackupCodesSql, ("$id", id.Value))!;
    }
}
