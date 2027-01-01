using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Reports;

/// <summary>How members report something, and how moderators decide about it.</summary>
internal static class ReportActions
{
    /// <summary>If nobody has decided until then, Node Admins see the report as well.</summary>
    public static readonly TimeSpan TimeForModerators = TimeSpan.FromDays(7);

    private const int ReportsPerPage = 20;

    // Enough for anyone who means it, and too few to bury the others.
    private const int MostPerReporter = 20;

    /// <summary>Saves a report about a message or about the Server itself.</summary>
    public static Reply Add(ServerContext context, ReportRequest request)
    {
        MessageRow? message = request.MessageId == 0
            ? null
            : MessageActions.FindReadable(context, request.MessageId);
        string reason = RequireReason(request.Reason);
        if (ReportStore.HasReported(context.Connection, context.Server, context.Account, message?.Id))
        {
            return new Reply();
        }

        ServerContext.Require(
            ReportStore.CountOf(context.Connection, context.Server, context.Account) < MostPerReporter,
            ErrorCode.TooMany);
        var report = new ReportRow(
            Id: 0,
            context.Server,
            message?.Place.Channel,
            message?.Id,
            context.Account,
            reason,
            context.Now);

        // Admins of the Server should not be the only ones who decide about themselves.
        bool isForNode = message is null || IsAdmin(context, message.Author);
        long visibleToNodeAt = isForNode ? context.Now : context.Now + (long)TimeForModerators.TotalMilliseconds;
        ReportStore.Add(context.Connection, context.Server, report, visibleToNodeAt);
        context.Announce(EventKind.ReportsChanged);
        return new Reply();
    }

    public static Reply List(ServerContext context, ListReportsRequest request)
    {
        ServerContext.Require(CanDecideSomewhere(context.Access), ErrorCode.NotAllowed);
        var list = new ReportList();

        // Reports that someone else has to decide are left out, so a page can be shorter than the others.
        List<ReportRow> reports = ReportStore.List(
            context.Connection,
            context.Server,
            (long)request.AfterReportId,
            ReportsPerPage + 1);
        list.HasMore = reports.Count > ReportsPerPage;
        foreach (ReportRow report in reports.Take(ReportsPerPage).Where(report => CanDecide(context, report)))
        {
            list.Reports.Add(Describe(context, report));
        }

        return new Reply { ReportList = list };
    }

    public static Reply Decide(ServerContext context, DecideReportRequest request)
    {
        ReportRow? report = ReportStore.Find(context.Connection, context.Server, (long)request.ReportId);
        ServerContext.Require(
            report?.Message is not null && IsVisible(context.Access, report),
            ErrorCode.NotFound);
        ServerContext.Require(CanDecide(context, report!), ErrorCode.NotAllowed);
        string answer = RequireReason(request.Answer);

        ReportStore.Remove(context.Connection, context.Server, report!.Id);
        string channel = MessageActions.FindChannelName(context, report.Channel!.Value);
        Answer(context.Connection, report, new ReportDecision(request.IsUpheld, channel, answer), context.Now);
        context.Log(LoggedAction.ReportDecided, subject: channel, reason: answer);
        context.Announce(EventKind.ReportsChanged);
        return new Reply();
    }

    /// <summary>Tells the member who has reported something what was decided.</summary>
    public static void Answer(SqliteConnection connection, ReportRow report, ReportDecision decision, long now)
    {
        if (report.Reporter is AccountId reporter)
        {
            NoticeKind kind = decision.IsUpheld ? NoticeKind.ReportUpheld : NoticeKind.ReportRejected;
            Notices.Add(
                connection,
                reporter,
                new NewNotice(kind, report.Server, decision.Place, decision.Answer),
                now);
        }
    }

    /// <summary>Tells whether the member can delete messages in any channel, and so gets reports.</summary>
    public static bool CanDecideSomewhere(MemberAccess access)
    {
        foreach (long channel in access.Profile.Channels)
        {
            if (access.CanRead(channel) && CanModerate(access.Profile.GetChannelLevels(channel)))
            {
                return true;
            }
        }

        return CanModerate(access.Profile.ServerLevels);
    }

    private static bool IsVisible(MemberAccess access, ReportRow report)
    {
        // Nobody can read a deleted channel, but its reports still need an answer.
        long channel = report.Channel!.Value;
        return access.CanRead(channel) || !access.HasChannel(channel);
    }

    private static bool CanDecide(ServerContext context, ReportRow report)
    {
        long channel = report.Channel!.Value;
        MemberAccess access = context.Access;
        bool canModerate = access.HasChannel(channel)
            ? access.CanRead(channel) && access.CanInChannel(
                channel,
                Permission.ModerateMessages,
                PermissionLevels.ModerateMessagesDelete,
                context.Time)
            : access.Can(Permission.ModerateMessages, PermissionLevels.ModerateMessagesDelete, context.Time);

        // Nobody decides about the own messages.
        return canModerate
            && MessageStore.Find(context.Connection, context.Server, report.Message!.Value)?.Author
                != context.Account;
    }

    private static bool CanModerate(ReadOnlySpan<byte> levels)
    {
        return levels[(int)Permission.ModerateMessages] >= PermissionLevels.ModerateMessagesDelete;
    }

    private static Report Describe(ServerContext context, ReportRow report)
    {
        return new Report
        {
            ReportId = (ulong)report.Id,
            Reason = report.Reason,
            ReportedAtMs = (ulong)report.ReportedAt,
            ReporterId = (ulong)report.Reporter!.Value.Value,

            // Deleted together with its channel, there is nothing left of the message.
            Message = MessageReader.Find(context.Connection, context.Server, report.Message!.Value)
                ?? new Message { MessageId = (ulong)report.Message.Value, IsDeleted = true },
        };
    }

    private static bool IsAdmin(ServerContext context, AccountId account)
    {
        return context.Permissions.Find(context.Connection, context.Server, account) is { IsAdmin: true };
    }

    private static string RequireReason(string entered)
    {
        string? reason = EnteredText.TidyReason(entered);
        ServerContext.Require(reason is not null, ErrorCode.InvalidReason);
        return reason!;
    }
}
