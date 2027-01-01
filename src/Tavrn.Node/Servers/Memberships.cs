using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Events;
using Tavrn.Node.Reports;

namespace Tavrn.Node.Servers;

/// <summary>What the accounts of the Node need to know about Servers, and the other way round.</summary>
internal static class Memberships
{
    /// <summary>Tells whether the account owns a Server that is not deleted. It cannot be deleted then.</summary>
    public static bool OwnsServer(SqliteConnection connection, AccountId account)
    {
        return ServerStore.CountOwned(connection, account) > 0;
    }

    /// <summary>
    /// Tells everyone on the Servers of an account that it looks different now: it has a new name, or it has come into
    /// the archive or back.
    /// </summary>
    public static void Announce(SqliteConnection connection, AccountId account)
    {
        foreach (ServerNumber server in MemberStore.ListServers(connection, account))
        {
            EventLog.AddForServer(connection, EventKind.MemberChanged, server, account.Value);
        }
    }

    /// <summary>
    /// Tells everyone on the Servers where an account has written that its messages are hidden now, because it has come
    /// into the archive, or that they are back. It may have left some of them.
    /// </summary>
    public static void AnnounceMessages(SqliteConnection connection, AccountId account)
    {
        foreach (ServerNumber server in MessageStore.ListServersOf(connection, account))
        {
            EventLog.AddForServer(connection, EventKind.MessagesOfAccountChanged, server, account.Value);
        }
    }

    /// <summary>
    /// Removes what the Servers know about an account whose time in the archive is over. Only the entries in their logs
    /// stay, without a name.
    /// </summary>
    public static void Forget(SqliteConnection connection, AccountId account)
    {
        // Everything else about a Server hangs on its Owner, so its deleted Servers go together with the account.
        foreach (ServerRow server in ServerStore.ListOwned(connection, account))
        {
            ServerStore.Expire(connection, server.Number);
        }

        MemberStore.ForgetAccount(connection, account);
        ReportStore.RemoveOf(connection, account);
        Notices.RemoveAll(connection, account);
    }
}
