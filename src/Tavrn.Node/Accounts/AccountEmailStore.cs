using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>SQL for the optional email address of an account.</summary>
internal static class AccountEmailStore
{
    private const string ReadSql = "SELECT email FROM accounts WHERE account_id = $id";
    private const string WriteSql = "UPDATE accounts SET email = $email WHERE account_id = $id";

    /// <summary>Returns the address, or nothing if the account has none.</summary>
    public static string? Read(SqliteConnection connection, AccountId id)
    {
        return connection.ReadValue(ReadSql, ("$id", id.Value)) as string;
    }

    /// <param name="connection">The connection of the change.</param>
    /// <param name="id">The account.</param>
    /// <param name="email">Must be confirmed by the owner. Nothing deletes the address.</param>
    /// <returns>How many rows changed.</returns>
    public static int Write(SqliteConnection connection, AccountId id, string? email)
    {
        return connection.Run(WriteSql, ("$id", id.Value), ("$email", email));
    }
}
