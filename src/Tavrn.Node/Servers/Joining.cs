using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Events;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>How people find a Server, get in and leave again.</summary>
internal static class Joining
{
    /// <summary>An application that nobody has answered is deleted after this time.</summary>
    public static readonly TimeSpan ApplicationLifetime = TimeSpan.FromDays(30);

    /// <summary>Limits what has to be sent when an app connects.</summary>
    public const int MostJoined = 100;

    private const int ServersPerPage = 50;
    private const int MostInvites = 200;
    private const int MostApplications = 200;
    private const int LongestInviteHours = 24 * 365;

    /// <summary>Lists the Servers that everyone on the Node can find.</summary>
    public static Reply List(SqliteConnection connection, AccountId account, ListServersRequest request)
    {
        // One more than shown, which tells whether there are more.
        List<(ServerRow Server, int Members)> found =
            ServerStore.ListListed(connection, request.AfterName, ServersPerPage + 1);
        IEnumerable<ListedServer> listed = found.Take(ServersPerPage)
            .Select(entry => DescribeListed(connection, account, entry.Server, (uint)entry.Members));
        return new Reply
        {
            ServerList = new ServerList { Servers = { listed }, HasMore = found.Count > ServersPerPage },
        };
    }

    /// <summary>Shows a Server to someone who may want to join it.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="account">Who wants to see it.</param>
    /// <param name="id">The ID of a listed Server.</param>
    /// <param name="inviteCode">The code of an invitation, which counts instead of the ID. Can be empty.</param>
    /// <param name="now">In milliseconds since 1970, UTC.</param>
    public static Reply Preview(
        SqliteConnection connection,
        AccountId account,
        ServerId? id,
        string inviteCode,
        long now)
    {
        (ServerRow server, _) = FindEntrance(connection, id, inviteCode, now);
        var preview = new ServerPreview
        {
            Server = DescribeListed(connection, account, server, MemberStore.Count(connection, server.Number)),
            Rules = ServerStore.ReadRules(connection, server.Number),
            BanReason = MemberStore.FindBan(connection, server.Number, account) ?? "",
        };
        return new Reply { ServerPreview = preview };
    }

    /// <summary>Lets someone in, or stores an application if someone on the Server has to decide.</summary>
    /// <returns>Which Server it is, and whether the person still has to wait.</returns>
    /// <exception cref="RefusedException">The person cannot join.</exception>
    public static (ServerRow Server, bool IsWaiting) Join(
        SqliteConnection connection,
        Permissions permissions,
        AccountId account,
        ServerId? id,
        JoinServerRequest request,
        long now)
    {
        (ServerRow server, FoundInvite? invite) = FindEntrance(connection, id, request.InviteCode, now);
        ServerContext.Require(
            MemberStore.FindBan(connection, server.Number, account) is null,
            ErrorCode.Banned);
        ServerContext.Require(
            !MemberStore.IsMember(connection, server.Number, account),
            ErrorCode.AlreadyMember);
        ServerContext.Require(
            request.AcceptsRules || ServerStore.ReadRules(connection, server.Number) == "",
            ErrorCode.RulesNotAccepted);
        ServerContext.Require(MemberStore.CountJoined(connection, account) < MostJoined, ErrorCode.TooMany);

        if (invite is null && server.JoinMode != JoinMode.Open)
        {
            Apply(connection, server, account, request.Message, now);
            return (server, IsWaiting: true);
        }

        if (invite is not null)
        {
            JoinStore.UseInvite(connection, server.Number, invite.Invite);
        }

        AddMember(connection, permissions, server.Number, account);
        return (server, IsWaiting: false);
    }

    public static Reply Leave(ServerContext context, LeaveServerRequest request)
    {
        ServerContext.Require(!context.Access.IsOwner, ErrorCode.IsOwner);
        if (request.DeletesMessages)
        {
            MessageRemovals.AddAuthor(context.Connection, context.Account, context.Server);
        }

        RemoveMember(context.Connection, context.Permissions, context.Server, context.Account);
        return new Reply();
    }

    /// <summary>Removes a member, however it came to that.</summary>
    public static void RemoveMember(
        SqliteConnection connection,
        Permissions permissions,
        ServerNumber server,
        AccountId account)
    {
        MemberStore.Remove(connection, server, account);
        permissions.MarkChanged(connection, server);
        EventLog.AddForServer(connection, EventKind.MemberChanged, server, account.Value);
        EventLog.AddForMember(connection, EventKind.ServerChanged, server, account);
    }

    /// <summary>Creates an invitation.</summary>
    /// <param name="context">Who asks for it, and where.</param>
    /// <param name="request">How long and how often it works.</param>
    /// <param name="repeated">
    /// The ID that the same request got before, if the app has lost the answer. The invitation then gets a new code,
    /// because the Node does not know the old one any more.
    /// </param>
    public static Reply CreateInvite(ServerContext context, CreateInviteRequest request, long? repeated)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersInvite);
        var code = OneTimeCode.Create();
        if (repeated is long known)
        {
            ServerContext.Require(
                JoinStore.ReplaceCode(context.Connection, context.Server, known, code.Hash()),
                ErrorCode.NotFound);
            return Describe(known, code);
        }

        ServerContext.Require(
            request.ValidHours is > 0 and <= LongestInviteHours && request.MostUses <= int.MaxValue,
            ErrorCode.InvalidRequest);
        JoinStore.RemoveOldInvites(context.Connection, context.Now);
        ServerContext.Require(
            JoinStore.CountInvites(context.Connection, context.Server) < MostInvites,
            ErrorCode.TooMany);

        var invite = new Invite
        {
            InviteId = (ulong)RandomId.Create(),
            CreatedBy = (ulong)context.Account.Value,
            ExpiresAtMs = (ulong)context.Time.AddHours(request.ValidHours).ToUnixTimeMilliseconds(),
        };
        if (request.MostUses > 0)
        {
            invite.UsesLeft = request.MostUses;
        }

        JoinStore.AddInvite(context.Connection, context.Server, invite, code.Hash());
        context.Log(LoggedAction.InviteCreated);
        return Describe((long)invite.InviteId, code);
    }

    public static Reply ListInvites(ServerContext context)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersInvite);
        List<Invite> invites = JoinStore.ListInvites(context.Connection, context.Server, context.Now);
        if (!context.Access.Can(Permission.AddingMembers, PermissionLevels.AddingMembersApprove, context.Time))
        {
            invites.RemoveAll(invite => invite.CreatedBy != (ulong)context.Account.Value);
        }

        return new Reply { InviteList = new InviteList { Invites = { invites } } };
    }

    /// <summary>Makes an invitation worthless. Everyone can do that with the own ones.</summary>
    public static Reply CancelInvite(ServerContext context, CancelInviteRequest request)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersInvite);
        long invite = (long)request.InviteId;
        AccountId? creator = JoinStore.FindCreator(context.Connection, context.Server, invite);
        bool isVisible = creator == context.Account
            || context.Access.Can(Permission.AddingMembers, PermissionLevels.AddingMembersApprove, context.Time);
        ServerContext.Require(creator is not null && isVisible, ErrorCode.NotFound);

        JoinStore.RemoveInvite(context.Connection, context.Server, invite);
        context.Log(LoggedAction.InviteCancelled);
        return new Reply();
    }

    public static Reply ListApplications(ServerContext context)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersApprove);
        List<Application> applications = JoinStore.ListApplications(context.Connection, context.Server);
        return new Reply { ApplicationList = new ApplicationList { Applications = { applications } } };
    }

    public static Reply AnswerApplication(ServerContext context, AnswerApplicationRequest request)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersApprove);
        var account = new AccountId((long)request.AccountId);

        // Gone if the person has withdrawn the account, or if someone else was faster.
        ServerContext.Require(
            JoinStore.RemoveApplication(context.Connection, context.Server, account),
            ErrorCode.NotFound);
        if (request.IsApproved)
        {
            ServerContext.Require(
                MemberStore.CountJoined(context.Connection, account) < MostJoined,
                ErrorCode.TooMany);
            AddMember(context.Connection, context.Permissions, context.Server, account);
        }
        else
        {
            EventLog.AddForMember(context.Connection, EventKind.ApplicationRefused, context.Server, account);
            context.Announce(EventKind.ApplicationsChanged);
        }

        context.Log(
            request.IsApproved ? LoggedAction.ApplicationApproved : LoggedAction.ApplicationRefused,
            account);
        return new Reply();
    }

    /// <summary>Finds the Server that someone wants to join, by an invitation or by its public ID.</summary>
    /// <exception cref="RefusedException">
    /// There is no such Server, or this person must not learn about it. Both look the same.
    /// </exception>
    private static (ServerRow Server, FoundInvite? Invite) FindEntrance(
        SqliteConnection connection,
        ServerId? id,
        string inviteCode,
        long now)
    {
        FoundInvite? invite = OneTimeCode.TryRead(inviteCode, out OneTimeCode? code)
            ? JoinStore.FindInvite(connection, code.Hash(), now)
            : null;
        ServerContext.Require(inviteCode == "" || invite is not null, ErrorCode.NotFound);

        ServerRow? server = invite is not null
            ? ServerStore.Read(connection, invite.Server)
            : id is ServerId known ? ServerStore.Find(connection, known) : null;
        bool isVisible = server is not null
            && !server.IsDeleted
            && !server.IsSuspended
            && (invite is not null || server.IsListed);
        ServerContext.Require(isVisible, ErrorCode.NotFound);
        return (server!, invite);
    }

    private static ListedServer DescribeListed(
        SqliteConnection connection,
        AccountId account,
        ServerRow server,
        uint members)
    {
        return new ListedServer
        {
            Server = ServerMessages.Describe(server),
            MemberCount = members,
            IsMember = MemberStore.IsMember(connection, server.Number, account),
            HasApplied = JoinStore.HasApplied(connection, server.Number, account),
        };
    }

    private static void Apply(
        SqliteConnection connection,
        ServerRow server,
        AccountId account,
        string message,
        long now)
    {
        ServerContext.Require(server.JoinMode == JoinMode.Application, ErrorCode.NotAllowed);
        string? tidyMessage = EnteredText.TidyText(message, EnteredText.LongestApplication);
        ServerContext.Require(tidyMessage is not null, ErrorCode.InvalidText);
        ServerContext.Require(
            JoinStore.HasApplied(connection, server.Number, account)
                || JoinStore.CountApplications(connection, server.Number) < MostApplications,
            ErrorCode.TooMany);

        JoinStore.Apply(connection, server.Number, account, tidyMessage!, now);
        EventLog.AddForServer(connection, EventKind.ApplicationsChanged, server.Number);
    }

    private static void AddMember(
        SqliteConnection connection,
        Permissions permissions,
        ServerNumber server,
        AccountId account)
    {
        bool hadApplied = JoinStore.RemoveApplication(connection, server, account);
        MemberStore.Add(connection, server, account, permissions.GetLayout(connection, server).UserRole.Id);
        ReadMarkerStore.Start(connection, server, account);
        permissions.MarkChanged(connection, server);
        EventLog.AddForMember(connection, EventKind.ServerChanged, server, account);
        EventLog.AddForServer(connection, EventKind.MemberChanged, server, account.Value);
        if (hadApplied)
        {
            EventLog.AddForServer(connection, EventKind.ApplicationsChanged, server);
        }
    }

    private static Reply Describe(long invite, OneTimeCode code)
    {
        return new Reply { CreatedInvite = new CreatedInvite { InviteId = (ulong)invite, Code = code.Reveal() } };
    }
}
