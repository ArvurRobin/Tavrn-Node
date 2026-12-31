using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Deletes accounts in two steps: a deleted account first goes into the archive, from which it can be restored, and is
/// emptied some time later. All of it happens within the change of the caller.
/// </summary>
internal static class AccountArchive
{
    /// <summary>How long a deleted account can be restored.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    /// <summary>Logs the account out everywhere and closes it.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="account">Which account.</param>
    /// <param name="deletesMessages">Whether the messages go together with the account, or stay without a name.</param>
    /// <param name="now">The current time.</param>
    /// <returns>False if it is the last Node Admin, who has to stay.</returns>
    public static bool TryAdd(SqliteConnection connection, AccountId account, bool deletesMessages, DateTimeOffset now)
    {
        if (AccountDeletionStore.IsLastNodeAdmin(connection, account))
        {
            return false;
        }

        AccountDeletionStore.Archive(connection, account, deletesMessages, now.ToUnixTimeMilliseconds());
        SessionStore.RemoveAll(connection, account);
        AccountCareStore.RemoveReset(connection, account);
        return true;
    }

    /// <summary>Empties the accounts whose time in the archive is over.</summary>
    /// <returns>How many accounts were emptied.</returns>
    public static int Empty(SqliteConnection connection, DateTimeOffset now)
    {
        long latest = (now - Lifetime).ToUnixTimeMilliseconds();
        List<AccountId> accounts = AccountDeletionStore.ListArchived(connection, latest);
        foreach (AccountId account in accounts)
        {
            AccountDeletionStore.Empty(connection, account);
        }

        return accounts.Count;
    }
}
