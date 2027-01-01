using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with other members: give roles and groups, and moderate.</summary>
internal static class MemberActions
{
    private const int MembersPerPage = 500;
    private const int MostBansListed = 500;
    private const uint LongestTimeOutSeconds = 28 * 24 * 60 * 60;

    public static Reply List(ServerContext context, ListMembersRequest request)
    {
        // One more than shown, which tells whether there are more.
        List<Member> members = MemberStore.List(
            context.Connection,
            context.Server,
            (long)request.AfterAccountId,
            MembersPerPage + 1,
            context.Now);
        return new Reply
        {
            MemberList = new MemberList
            {
                Members = { members.Take(MembersPerPage) },
                HasMore = members.Count > MembersPerPage,
            },
        };
    }

    /// <summary>Lists who is online at the moment and does not hide it.</summary>
    public static Reply ListOnline(ServerContext context)
    {
        IEnumerable<ulong> online = context.Services.Online
            .FindOnline(MemberStore.ListIds(context.Connection, context.Server))
            .Select(account => (ulong)account.Value);
        return new Reply { AccountList = new AccountList { AccountIds = { online } } };
    }

    public static Reply SetRole(ServerContext context, SetMemberRoleRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsAssign);
        MemberAccess member = FindManageable(context, request.AccountId);
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        RoleLayout? role = layout.FindRole((long)request.RoleId);
        ServerContext.Require(role is not null, ErrorCode.NotFound);
        ServerContext.Require(context.Access.StandsAbove(role!), ErrorCode.NotAllowed);

        MemberStore.SetRole(context.Connection, context.Server, member.Account, role!.Id);
        context.RequireOwnRights(member.Profile, CreateProfile(context, layout, member.Account));
        context.Log(
            LoggedAction.MemberRoleChanged,
            member.Account,
            RoleStore.FindRoleName(context.Connection, context.Server, role.Id));
        FinishMemberChange(context, member.Account);
        return new Reply();
    }

    public static Reply SetGroup(ServerContext context, SetGroupMemberRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsAssign);
        long group = (long)request.GroupId;
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        ServerContext.Require(layout.FindGroup(group) is not null, ErrorCode.NotFound);

        // Admins may already do everything, so their own groups change nothing.
        bool isOwnAsAdmin = context.Access.IsAdmin && request.AccountId == (ulong)context.Account.Value;
        MemberAccess member = isOwnAsAdmin ? context.Access : FindManageable(context, request.AccountId);

        bool hasChanged = request.IsMember
            ? MemberStore.AddToGroup(context.Connection, context.Server, member.Account, group)
            : MemberStore.RemoveFromGroup(context.Connection, context.Server, member.Account, group);
        if (!hasChanged)
        {
            return new Reply();
        }

        context.RequireOwnRights(member.Profile, CreateProfile(context, layout, member.Account));
        context.Log(
            request.IsMember ? LoggedAction.MemberAddedToGroup : LoggedAction.MemberRemovedFromGroup,
            member.Account,
            RoleStore.FindGroupName(context.Connection, context.Server, group));
        FinishMemberChange(context, member.Account);
        return new Reply();
    }

    public static Reply Remove(ServerContext context, RemoveMemberRequest request)
    {
        context.Require(Permission.ModerateMembers, PermissionLevels.ModerateMembersRemove);
        MemberAccess member = FindManageable(context, request.AccountId);
        string? reason = EnteredText.TidyText(request.Reason, EnteredText.LongestReason);
        ServerContext.Require(reason is not null, ErrorCode.InvalidReason);

        Joining.RemoveMember(context.Connection, context.Permissions, context.Server, member.Account);
        context.Log(LoggedAction.MemberRemoved, member.Account, reason: reason!);
        return new Reply();
    }

    public static Reply TimeOut(ServerContext context, TimeOutMemberRequest request)
    {
        context.Require(Permission.ModerateMembers, PermissionLevels.ModerateMembersTimeOut);
        MemberAccess member = FindManageable(context, request.AccountId);
        if (request.Seconds == 0)
        {
            if (MemberStore.EndTimeOut(context.Connection, context.Server, member.Account, context.Now))
            {
                context.Log(LoggedAction.TimeOutEnded, member.Account);
                FinishMemberChange(context, member.Account);
            }

            return new Reply();
        }

        ServerContext.Require(request.Seconds <= LongestTimeOutSeconds, ErrorCode.InvalidRequest);
        ServerContext.Require(!member.IsAdmin, ErrorCode.NotAllowed);
        string reason = RequireReason(request.Reason);
        long endsAt = context.Time.AddSeconds(request.Seconds).ToUnixTimeMilliseconds();
        MemberStore.SetTimeOut(context.Connection, context.Server, member.Account, new TimeOut(reason, endsAt));
        context.Log(LoggedAction.MemberTimedOut, member.Account, reason: reason);
        FinishMemberChange(context, member.Account);
        return new Reply();
    }

    /// <summary>Removes someone for good. This also works for people who have only applied.</summary>
    public static Reply Ban(ServerContext context, BanMemberRequest request)
    {
        context.Require(Permission.ModerateMembers, PermissionLevels.ModerateMembersBan);
        var account = new AccountId((long)request.AccountId);

        // Anyone else is not found. Otherwise the list of bans would show the names of accounts that the member only
        // guessed the numbers of.
        bool hasApplied = JoinStore.RemoveApplication(context.Connection, context.Server, account);
        if (!hasApplied)
        {
            FindManageable(context, request.AccountId);
        }

        string reason = RequireReason(request.Reason);
        MemberStore.Ban(context.Connection, context.Server, account, reason, context.Now);
        if (hasApplied)
        {
            context.Announce(EventKind.ApplicationsChanged);
            EventLog.AddForMember(context.Connection, EventKind.ServerChanged, context.Server, account);
        }
        else
        {
            Joining.RemoveMember(context.Connection, context.Permissions, context.Server, account);
        }

        context.Log(LoggedAction.MemberBanned, account, reason: reason);
        return new Reply();
    }

    public static Reply LiftBan(ServerContext context, LiftBanRequest request)
    {
        context.Require(Permission.ModerateMembers, PermissionLevels.ModerateMembersBan);
        var account = new AccountId((long)request.AccountId);
        ServerContext.Require(
            MemberStore.LiftBan(context.Connection, context.Server, account),
            ErrorCode.NotFound);
        context.Log(LoggedAction.BanLifted, account);
        return new Reply();
    }

    public static Reply ListBans(ServerContext context)
    {
        context.Require(Permission.ModerateMembers, PermissionLevels.ModerateMembersBan);
        List<Ban> bans = MemberStore.ListBans(context.Connection, context.Server, MostBansListed);
        return new Reply { BanList = new BanList { Bans = { bans } } };
    }

    /// <summary>Returns another member whom this one may manage.</summary>
    /// <exception cref="RefusedException">
    /// There is no such member, or it is the own account, the Owner, or someone who does not stand below.
    /// </exception>
    public static MemberAccess FindManageable(ServerContext context, ulong account)
    {
        MemberAccess? member =
            context.Permissions.Find(context.Connection, context.Server, new AccountId((long)account));
        ServerContext.Require(member is not null, ErrorCode.NotFound);
        ServerContext.Require(
            !member!.IsOwner && member.Account != context.Account && context.Access.StandsAbove(member.Role),
            ErrorCode.NotAllowed);
        return member;
    }

    /// <summary>Works out what a member may do with other roles, groups and channels than the current ones.</summary>
    public static AccessProfile CreateProfile(ServerContext context, ServerLayout layout, AccountId account)
    {
        MemberRow member = LayoutStore.FindMember(context.Connection, context.Server, account)!;
        List<long> groups = LayoutStore.ReadGroupsOf(context.Connection, context.Server, account);
        return layout.CreateProfile(layout.FindRole(member.Role)!, groups, account);
    }

    /// <summary>Tells everyone how the member is now, and the member what it may do.</summary>
    private static void FinishMemberChange(ServerContext context, AccountId account)
    {
        context.Permissions.MarkChanged(context.Connection, context.Server);
        context.Announce(EventKind.MemberChanged, account.Value);
        EventLog.AddForMember(context.Connection, EventKind.AccessChanged, context.Server, account);
        EventLog.AddForMember(context.Connection, EventKind.RolesChanged, context.Server, account);
    }

    private static string RequireReason(string entered)
    {
        string? reason = EnteredText.TidyReason(entered);
        ServerContext.Require(reason is not null, ErrorCode.InvalidReason);
        return reason!;
    }
}
