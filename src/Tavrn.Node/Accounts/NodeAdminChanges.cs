using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>Lets only Node Admins change something.</summary>
internal static class NodeAdminChanges
{
    /// <summary>
    /// Makes a change if this account is a Node Admin. That is checked within the change itself, so the right cannot be
    /// lost in between.
    /// </summary>
    public static async Task<AccountActionError> WriteForNodeAdminAsync(
        this Database database,
        AccountId nodeAdmin,
        Func<SqliteConnection, AccountActionError> change,
        CancellationToken cancellationToken)
    {
        return await database.WriteAsync(
            connection => AccountStore.IsNodeAdmin(connection, nodeAdmin)
                ? change(connection)
                : AccountActionError.NotAllowed,
            cancellationToken);
    }

    /// <summary>
    /// Makes a change if this account is a Node Admin. It returns false if what it should change does not exist.
    /// </summary>
    public static Task<AccountActionError> WriteForNodeAdminAsync(
        this Database database,
        AccountId nodeAdmin,
        Func<SqliteConnection, bool> tryChange,
        CancellationToken cancellationToken)
    {
        return database.WriteForNodeAdminAsync(
            nodeAdmin,
            connection => tryChange(connection) ? AccountActionError.None : AccountActionError.NotFound,
            cancellationToken);
    }
}
