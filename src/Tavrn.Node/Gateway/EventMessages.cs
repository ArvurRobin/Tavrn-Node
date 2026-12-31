using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Turns entries of the event log into messages for apps. The log only says what has changed, so each message contains
/// how it is now.
/// </summary>
internal static class EventMessages
{
    /// <summary>Creates the finished message.</summary>
    /// <returns>Nothing if there is nothing left to tell, for example because the account no longer exists.</returns>
    public static byte[]? Create(SqliteConnection connection, StoredEvent stored)
    {
        var change = new Event { EventId = (ulong)stored.Id };
        switch (stored.Kind)
        {
            case EventKind.AccountChanged:
                AccountIdentity? account = AccountStore.FindIdentity(connection, stored.Account);
                if (account is null)
                {
                    return null;
                }

                change.AccountChanged = Describe(account);
                break;

            case EventKind.SessionsChanged:
                change.SessionsChanged = new SessionsChanged();
                break;

            default:
                throw new InvalidOperationException($"No message exists for the event {stored.Kind}.");
        }

        return new NodeMessage { Event = change }.ToByteArray();
    }

    public static Account Describe(AccountIdentity account)
    {
        return new Account
        {
            AccountId = (ulong)account.Id.Value,
            Username = account.Username,
            IsNodeAdmin = account.IsNodeAdmin,
        };
    }
}
