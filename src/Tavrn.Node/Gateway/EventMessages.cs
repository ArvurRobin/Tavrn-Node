using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Turns entries of the event log into messages for apps. The log only says what has changed, so each message contains
/// how it is now. People who may see different things get different messages.
/// </summary>
internal sealed class EventMessages
{
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public EventMessages(Permissions permissions, TimeProvider time)
    {
        _permissions = permissions;
        _time = time;
    }

    /// <summary>Creates the finished messages for some events.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="events">The events in their order.</param>
    /// <param name="audience">Who is connected. Nobody else gets a message.</param>
    /// <returns>
    /// Who gets which message, in the order of the events. Nobody gets one if there is nothing left to tell, for
    /// example because the account no longer exists.
    /// </returns>
    public List<(AccountId Account, byte[] Message)> Create(
        SqliteConnection connection,
        List<StoredEvent> events,
        IReadOnlySet<AccountId> audience)
    {
        var messages = new List<(AccountId Account, byte[] Message)>(events.Count);
        foreach (StoredEvent stored in SkipRepeated(events))
        {
            if (stored.Server is not null)
            {
                AddServerEvent(connection, stored, audience, messages);
            }
            else if (audience.Contains(stored.Account!.Value)
                && DescribeAccountEvent(connection, stored) is Event change)
            {
                messages.Add((stored.Account.Value, Finish(change, stored)));
            }
        }

        return messages;
    }

    public static Account Describe(AccountIdentity account)
    {
        return new Account
        {
            AccountId = (ulong)account.Id.Value,
            Username = account.Username,
            IsNodeAdmin = account.IsNodeAdmin,
            HidesOnlineStatus = account.HidesOnlineStatus,
        };
    }

    /// <summary>Leaves out each event that comes again later, because the later message says the same.</summary>
    private static List<StoredEvent> SkipRepeated(List<StoredEvent> events)
    {
        var later = new HashSet<StoredEvent>(events.Count);
        var kept = new List<StoredEvent>(events.Count);
        for (int i = events.Count - 1; i >= 0; i--)
        {
            // Everything except for the number.
            if (later.Add(events[i] with { Id = 0 }))
            {
                kept.Add(events[i]);
            }
        }

        kept.Reverse();
        return kept;
    }

    private static Event? DescribeAccountEvent(SqliteConnection connection, StoredEvent stored)
    {
        switch (stored.Kind)
        {
            case EventKind.AccountChanged:
                AccountIdentity? account = AccountStore.FindIdentity(connection, stored.Account!.Value);
                return account is null ? null : new Event { AccountChanged = Describe(account) };

            case EventKind.SessionsChanged:
                return new Event { SessionsChanged = new SessionsChanged() };

            case EventKind.NoticesChanged:
                return new Event { NoticesChanged = new NoticesChanged() };

            default:
                throw new InvalidOperationException($"No message exists for the event {stored.Kind}.");
        }
    }

    private static byte[] Finish(Event change, StoredEvent stored)
    {
        change.EventId = (ulong)stored.Id;
        return new NodeMessage { Event = change }.ToByteArray();
    }

    private void AddServerEvent(
        SqliteConnection connection,
        StoredEvent stored,
        IReadOnlySet<AccountId> audience,
        List<(AccountId Account, byte[] Message)> messages)
    {
        ServerRow? server = ServerStore.Read(connection, stored.Server!.Value);
        if (server is null)
        {
            return;
        }

        if (ChatEvents.Describes(stored.Kind))
        {
            AddChatEvent(connection, stored, server, audience, messages);
            return;
        }

        var id = ByteString.CopyFrom(server.Id.ToByteArray());

        // Created once for everyone who sees the same.
        var finished = new Dictionary<object, byte[]?>();
        foreach (AccountId account in FindRecipients(connection, stored, audience))
        {
            MemberAccess? access = _permissions.Find(connection, server.Number, account);
            object variant = ChooseVariant(stored.Kind, account, access);
            if (!finished.TryGetValue(variant, out byte[]? message))
            {
                Event? change = DescribeServerEvent(connection, stored, server, account, access);
                if (change is not null)
                {
                    change.ServerId = id;
                    message = Finish(change, stored);
                }

                finished.Add(variant, message);
            }

            if (message is not null)
            {
                messages.Add((account, message));
            }
        }
    }

    private void AddChatEvent(
        SqliteConnection connection,
        StoredEvent stored,
        ServerRow server,
        IReadOnlySet<AccountId> audience,
        List<(AccountId Account, byte[] Message)> messages)
    {
        // Nobody can open the Server while it is closed. When it opens again, apps load everything anew.
        if (audience.Count == 0
            || server.IsSuspended
            || server.IsDeleted
            || ChatEvents.Describe(connection, server.Number, stored) is not (Event change, var isVisible))
        {
            return;
        }

        change.ServerId = ByteString.CopyFrom(server.Id.ToByteArray());
        byte[] message = Finish(change, stored);
        foreach (AccountId account in FindRecipients(connection, stored, audience))
        {
            if (_permissions.Find(connection, server.Number, account) is MemberAccess access && isVisible(access))
            {
                messages.Add((account, message));
            }
        }
    }

    private static IEnumerable<AccountId> FindRecipients(
        SqliteConnection connection,
        StoredEvent stored,
        IReadOnlySet<AccountId> audience)
    {
        if (stored.Account is AccountId single)
        {
            return audience.Contains(single) ? [single] : [];
        }

        // An app that catches up is alone, and was already found through its membership.
        return audience.Count <= 1
            ? audience
            : MemberStore.ListIds(connection, stored.Server!.Value).Where(audience.Contains);
    }

    /// <summary>Names what makes the message of this account different from the messages of others.</summary>
    private object ChooseVariant(EventKind kind, AccountId account, MemberAccess? access)
    {
        if (access is null)
        {
            return account;
        }

        return kind switch
        {
            EventKind.ServerChanged => (access.IsAdmin, access.IsOwner),
            EventKind.AccessChanged when access.IsTimedOut(_time.GetUtcNow()) => account,
            EventKind.AccessChanged => (access.Profile, access.Role.Id),
            EventKind.RolesChanged => ServerMessages.SeesRoleLevels(access),
            EventKind.ApplicationsChanged => CanApprove(access),
            EventKind.MemberChanged => true,
            _ => account,
        };
    }

    private Event? DescribeServerEvent(
        SqliteConnection connection,
        StoredEvent stored,
        ServerRow server,
        AccountId account,
        MemberAccess? access)
    {
        if (stored.Kind == EventKind.ServerChanged)
        {
            return DescribeServerChange(connection, server, account, access);
        }

        if (stored.Kind == EventKind.ApplicationRefused)
        {
            return new Event { ApplicationRefused = new ApplicationRefused() };
        }

        // Nobody can open the Server while it is closed. When it opens again, apps load everything anew.
        if (access is null || server.IsSuspended || server.IsDeleted)
        {
            return null;
        }

        switch (stored.Kind)
        {
            case EventKind.AccessChanged:
                ServerAccess described = ServerMessages.DescribeAccess(connection, server.Number, access, GetNow());
                return new Event { AccessChanged = described };

            case EventKind.RolesChanged:
                RoleList roles = ServerMessages.DescribeRoles(
                    connection,
                    server.Number,
                    _permissions.GetLayout(connection, server.Number),
                    ServerMessages.SeesRoleLevels(access));
                return new Event { RolesChanged = roles };

            case EventKind.MemberChanged:
                return DescribeMemberChange(connection, server.Number, new AccountId(stored.Item!.Value));

            case EventKind.ApplicationsChanged:
                return CanApprove(access) ? new Event { ApplicationsChanged = new ApplicationsChanged() } : null;

            default:
                throw new InvalidOperationException($"No message exists for the event {stored.Kind}.");
        }
    }

    private static Event DescribeServerChange(
        SqliteConnection connection,
        ServerRow server,
        AccountId account,
        MemberAccess? access)
    {
        bool isGone = access is null
            || (server.IsDeleted && (server.IsDeletedByNodeAdmin || !access.IsOwner));
        return isGone
            ? new Event
            {
                ServerRemoved = new ServerRemoved
                {
                    BanReason = MemberStore.FindBan(connection, server.Number, account) ?? "",
                },
            }
            : new Event { ServerChanged = ServerMessages.DescribeJoined(server, access!) };
    }

    private Event DescribeMemberChange(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        Member? member = MemberStore.Find(connection, server, account, GetNow());
        return member is null
            ? new Event { MemberRemoved = new MemberRemoved { AccountId = (ulong)account.Value } }
            : new Event { MemberChanged = member };
    }

    private static bool CanApprove(MemberAccess access)
    {
        return access.Profile.GetLevel(Permission.AddingMembers) >= PermissionLevels.AddingMembersApprove;
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
