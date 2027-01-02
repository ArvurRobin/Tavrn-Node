using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with invitations to their Server.</summary>
internal static class InviteActions
{
    private const int MostInvites = 200;
    private const int LongestInviteHours = 24 * 365;

    /// <summary>Creates an invitation.</summary>
    /// <param name="context">Who asks for it, and where.</param>
    /// <param name="request">How long and how often it works.</param>
    /// <param name="repeated">
    /// The ID that the same request got before, if the app has lost the answer. The invitation then gets a new code,
    /// because the Node does not know the old one any more.
    /// </param>
    public static Reply Create(ServerContext context, CreateInviteRequest request, long? repeated)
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

    public static Reply List(ServerContext context)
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
    public static Reply Cancel(ServerContext context, CancelInviteRequest request)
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

    private static Reply Describe(long invite, OneTimeCode code)
    {
        return new Reply { CreatedInvite = new CreatedInvite { InviteId = (ulong)invite, Code = code.Reveal() } };
    }
}
