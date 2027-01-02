using Microsoft.Data.Sqlite;
using Tavrn.Node.Chat;
using Tavrn.Node.Repositories;
using Tavrn.Node.Servers;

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
    public static ArchiveResult Add(
        SqliteConnection connection,
        AccountId account,
        bool deletesMessages,
        DateTimeOffset now)
    {
        if (AccountDeletionStore.IsLastNodeAdmin(connection, account))
        {
            return ArchiveResult.LastNodeAdmin;
        }

        if (Memberships.OwnsServer(connection, account))
        {
            return ArchiveResult.OwnsServer;
        }

        AccountDeletionStore.Archive(connection, account, deletesMessages, now.ToUnixTimeMilliseconds());
        SessionStore.RemoveAll(connection, account);
        AccountCareStore.RemoveReset(connection, account);
        Memberships.Announce(connection, account);
        if (deletesMessages)
        {
            Memberships.AnnounceMessages(connection, account);
        }

        return ArchiveResult.Archived;
    }

    /// <summary>Brings an account back from the archive, together with its places on the Servers.</summary>
    /// <returns>False if there is no such account in the archive.</returns>
    public static bool TryRestore(SqliteConnection connection, AccountId account, DateTimeOffset now)
    {
        bool hidMessages = AccountDeletionStore.DeletesMessages(connection, account);
        if (!AccountDeletionStore.Restore(connection, account, now.ToUnixTimeMilliseconds()))
        {
            return false;
        }

        Memberships.Announce(connection, account);
        if (hidMessages)
        {
            Memberships.AnnounceMessages(connection, account);
        }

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
            if (AccountDeletionStore.DeletesMessages(connection, account))
            {
                MessageRemovals.AddAuthor(connection, account, server: null);
                ItemActions.RemoveAllOf(connection, account, server: null);
            }

            Memberships.Forget(connection, account);
            AccountDeletionStore.Empty(connection, account);
        }

        return accounts.Count;
    }
}
