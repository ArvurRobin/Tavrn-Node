using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>Applications of people who want to join a Server, and what its members do with them.</summary>
internal static class ApplicationActions
{
    /// <summary>An application that nobody has answered is deleted after this time.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private const int MostApplications = 200;

    /// <summary>Stores an application, until someone answers it.</summary>
    /// <exception cref="RefusedException">The Server does not take applications, or not this one.</exception>
    public static void Apply(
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

    public static Reply List(ServerContext context)
    {
        context.Require(Permission.AddingMembers, PermissionLevels.AddingMembersApprove);
        List<Application> applications = JoinStore.ListApplications(context.Connection, context.Server);
        return new Reply { ApplicationList = new ApplicationList { Applications = { applications } } };
    }

    public static Reply Answer(ServerContext context, AnswerApplicationRequest request)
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
                MemberStore.CountJoined(context.Connection, account) < Joining.MostJoined,
                ErrorCode.TooMany);
            Joining.AddMember(context.Connection, context.Permissions, context.Server, account);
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
}
