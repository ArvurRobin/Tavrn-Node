using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Chat;
using Tavrn.Node.Events;
using Tavrn.Node.Mail;
using Tavrn.Node.Reports;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>
/// The reports that Node Admins decide: those of the public form, those about a Server or its Admins, and those that
/// the moderators of a Server have not decided in time. Node Admins see the reported message, and nothing else of the
/// channel.
/// </summary>
internal sealed class ReportAdministration
{
    private const int MostListed = 50;

    private readonly Database _database;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;

    public ReportAdministration(Database database, NodeMail mail, TimeProvider time)
    {
        _database = database;
        _mail = mail;
        _time = time;
    }

    public async Task<NodeReportList> ListAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(
            connection =>
            {
                List<NodeReportRow> rows = PublicReportStore.ListForNode(connection, GetNow(), MostListed + 1);
                return new NodeReportList(
                    [.. rows.Take(MostListed).Select(row => Describe(connection, row))],
                    rows.Count > MostListed);
            },
            cancellationToken);
    }

    /// <summary>Ends a report, and tells the reporter and the author of a deleted message about it.</summary>
    public async Task<(AdministrationProblem Problem, DecidedReport? Decided)> DecideAsync(
        AccountId nodeAdmin,
        DecideNodeReportRequest request,
        CancellationToken cancellationToken)
    {
        string? answer = EnteredText.TidyReason(request.Answer);
        if (answer is null)
        {
            return (new AdministrationProblem(AdministrationError.InvalidReason), null);
        }

        DecideNodeReportRequest tidy = request with { Answer = answer };
        NodeReportRow? decided = null;
        AccountActionError error = await _database.WriteForNodeAdminAsync(
            new ActionEntry(LoggedAction.ReportDecided, nodeAdmin, Reason: answer),
            _time,
            connection =>
            {
                decided = PublicReportStore.FindForNode(connection, request.Id, GetNow());
                if (decided is null)
                {
                    return false;
                }

                Decide(connection, nodeAdmin, decided.Report, tidy);
                return true;
            },
            cancellationToken);
        if (error != AccountActionError.None)
        {
            return (AdministrationProblem.From(error), null);
        }

        string? unreached = await AnswerByEmailAsync(decided!.Form, tidy, cancellationToken);
        return (default, new DecidedReport(unreached));
    }

    private static NodeReport Describe(SqliteConnection connection, NodeReportRow row)
    {
        ReportRow report = row.Report;
        if (row.Form is PublicReport form)
        {
            return new NodeReport(
                report.Id,
                report.ReportedAt,
                report.Reason,
                Server: null,
                form.Place,
                form.Name,
                form.Email,
                Author: null,
                Text: null,
                IsAboutMessage: false);
        }

        ServerNumber server = report.Server!.Value;
        Message? message = report.Message is long id ? MessageReader.Find(connection, server, id) : null;
        bool isReadable = message is { IsDeleted: false };
        return new NodeReport(
            report.Id,
            report.ReportedAt,
            report.Reason,
            ServerStore.Read(connection, server)!.DisplayName,
            FindChannelName(connection, report),
            AccountStore.ReadUsername(connection, report.Reporter!.Value),
            Email: "",
            isReadable ? message!.AuthorName : null,
            isReadable ? message!.Text : null,
            report.Message is not null);
    }

    private static string FindChannelName(SqliteConnection connection, ReportRow report)
    {
        return report.Channel is long channel
            ? ChannelStore.Find(connection, report.Server!.Value, channel)?.Name ?? ""
            : "";
    }

    private void Decide(
        SqliteConnection connection,
        AccountId nodeAdmin,
        ReportRow report,
        DecideNodeReportRequest request)
    {
        PublicReportStore.RemoveForNode(connection, report.Id);
        if (report.Server is not ServerNumber server)
        {
            return;
        }

        string channel = FindChannelName(connection, report);
        var decision = new ReportDecision(request.IsUpheld, channel, request.Answer);
        ReportActions.Answer(connection, report, decision, GetNow());

        // The Server should see what Node Admins do with it.
        var entry = new ActionEntry(
            LoggedAction.ReportDecided,
            nodeAdmin,
            IsByNodeAdmin: true,
            Subject: channel,
            Reason: request.Answer);
        ActionLogStore.Add(connection, server, entry, GetNow());
        EventLog.AddForServer(connection, EventKind.ReportsChanged, server);
        if (request.DeletesMessage && report.Message is long message)
        {
            DeleteMessage(connection, server, message, entry with { Action = LoggedAction.MessageDeleted });
        }
    }

    private void DeleteMessage(SqliteConnection connection, ServerNumber server, long id, ActionEntry entry)
    {
        if (MessageStore.Find(connection, server, id) is not MessageRow message)
        {
            return;
        }

        var notice = new NewNotice(NoticeKind.MessageDeleted, server, entry.Subject, entry.Reason);
        Notices.Add(connection, message.Author, notice, GetNow());
        ActionLogStore.Add(connection, server, entry with { Account = message.Author }, GetNow());
        MessageStore.Delete(connection, server, id);
        EventLog.AddForServer(connection, EventKind.MessageChanged, server, id);
    }

    /// <returns>The address, if the Node could not send the decision there.</returns>
    private async Task<string?> AnswerByEmailAsync(
        PublicReport? form,
        DecideNodeReportRequest request,
        CancellationToken cancellationToken)
    {
        if (form is null or { Email: "" })
        {
            return null;
        }

        MailResult result = await _mail.SendAsync(
            (nodeName, nodeAddress) => MailTexts.ReportDecided(
                form.Email,
                nodeName,
                nodeAddress,
                request.IsUpheld,
                request.Answer),
            cancellationToken);
        return result == MailResult.Sent ? null : form.Email;
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
