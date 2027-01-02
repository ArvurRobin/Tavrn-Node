using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Accounts;
using Tavrn.Node.Exports;
using Tavrn.Node.Login;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>The part of the REST API for Node Admins.</summary>
internal static class AdministrationEndpoints
{
    private const string ApiPath = "/api/admin";

    public static void MapAdministration(this WebApplication application)
    {
        IServiceProvider services = application.Services;
        ApiGate gate = services.GetRequiredService<ApiGate>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapNode(gate, services.GetRequiredService<NodeAdministration>());
        api.MapSignUps(gate, services.GetRequiredService<AccountAdministration>());
        api.MapAccounts(gate, services.GetRequiredService<AccountCare>());
        api.MapLinks(gate, services.GetRequiredService<PersonalLinks>());
        api.MapMail(gate, services.GetRequiredService<MailAdministration>());
        api.MapServers(
            gate,
            services.GetRequiredService<ServerAdministration>(),
            services.GetRequiredService<ServerSupervision>());
        api.MapAccountData(
            gate,
            services.GetRequiredService<AccountDataAdministration>(),
            services.GetRequiredService<AccountExport>());
        api.MapReports(gate, services.GetRequiredService<ReportAdministration>());
        api.MapBackups(gate, services.GetRequiredService<BackupAdministration>());
        api.MapUpdates(gate, services.GetRequiredService<UpdateAdministration>());
    }

    private static void MapNode(this RouteGroupBuilder api, ApiGate gate, NodeAdministration node)
    {
        api.MapGet("", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await node.ReadAsync(context.RequestAborted),
            AdministrationFormat.Default.AdministrationState)));
        api.MapPost("/sign-up", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.SignUpSettings,
            request => node.SaveSignUpAsync(session.Account, request, context.RequestAborted))));
        api.MapPost("/legal", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.LegalInformation,
            request => node.SaveLegalAsync(session.Account, request, context.RequestAborted))));
        api.MapPost("/connections", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.ConnectionLimitRequest,
            request => node.SaveConnectionLimitAsync(
                session.Account,
                request.ConnectionsPerAddress,
                context.RequestAborted))));
        api.MapPost("/inactivity", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.InactivityRequest,
            request => node.SaveInactivityAsync(session.Account, request.Months, context.RequestAborted))));
    }

    private static void MapSignUps(this RouteGroupBuilder api, ApiGate gate, AccountAdministration accounts)
    {
        api.MapPost("/invites/cancel", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.CancelInviteRequest,
            async request => AdministrationProblem.From(
                await accounts.CancelInviteAsync(session.Account, request.Id, context.RequestAborted)))));
        api.MapPost("/accounts/approve", gate.ForNodeAdmins((context, session) => ChangeAccountAsync(
            context,
            account => accounts.ApproveAsync(session.Account, account, context.RequestAborted))));
        api.MapPost("/accounts/refuse", gate.ForNodeAdmins((context, session) => ChangeAccountAsync(
            context,
            account => accounts.RefuseAsync(session.Account, account, context.RequestAborted))));
    }

    private static void MapAccounts(this RouteGroupBuilder api, ApiGate gate, AccountCare care)
    {
        api.MapGet("/accounts", gate.ForNodeAdmins((context, _) => SearchAccountsAsync(context, care)));
        api.MapPost("/accounts/suspend", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.SuspendAccountRequest,
            async request => AdministrationProblem.From(await care.SuspendAsync(
                session.Account,
                new AccountId(request.AccountId),
                request.Reason,
                context.RequestAborted)))));
        api.MapPost("/accounts/lift-suspension", gate.ForNodeAdmins((context, session) => ChangeAccountAsync(
            context,
            account => care.LiftSuspensionAsync(session.Account, account, context.RequestAborted))));
        api.MapPost("/accounts/restore", gate.ForNodeAdmins((context, session) => ChangeAccountAsync(
            context,
            account => care.RestoreAsync(session.Account, account, context.RequestAborted))));
    }

    private static void MapLinks(this RouteGroupBuilder api, ApiGate gate, PersonalLinks links)
    {
        api.MapPost("/invites", gate.ForNodeAdmins((context, session) => AdministrationAnswer.AnswerAsync(
            context,
            AdministrationFormat.Default.CreateInviteRequest,
            request => links.InviteAsync(session, request, context.RequestAborted),
            AdministrationFormat.Default.CreatedLink)));
        api.MapPost("/accounts/reset", gate.ForNodeAdmins((context, session) => AdministrationAnswer.AnswerAsync(
            context,
            AdministrationFormat.Default.ConfirmedAccountRequest,
            request => links.ResetLoginAsync(session, request, context.RequestAborted),
            AdministrationFormat.Default.CreatedLink)));
    }

    private static void MapMail(this RouteGroupBuilder api, ApiGate gate, MailAdministration mail)
    {
        api.MapPost("/mail", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.SaveMailRequest,
            request => mail.SaveAsync(session, request, context.RequestAborted))));
        api.MapPost("/mail/test", gate.ForNodeAdmins((context, _) => AdministrationAnswer.AnswerAsync(
            context,
            AdministrationFormat.Default.TestMailRequest,
            request => mail.TestAsync(request, context.RequestAborted),
            AdministrationFormat.Default.TestedMail)));
        api.MapPost("/mail/remove", gate.ForNodeAdmins(async (context, session) =>
        {
            await mail.RemoveAsync(session.Account, context.RequestAborted);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        }));
    }

    private static void MapReports(this RouteGroupBuilder api, ApiGate gate, ReportAdministration reports)
    {
        api.MapGet("/reports", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await reports.ListAsync(context.RequestAborted),
            AdministrationFormat.Default.NodeReportList)));
        api.MapPost("/reports/decide", gate.ForNodeAdmins((context, session) => AdministrationAnswer.AnswerAsync(
            context,
            AdministrationFormat.Default.DecideNodeReportRequest,
            request => reports.DecideAsync(session.Account, request, context.RequestAborted),
            AdministrationFormat.Default.DecidedReport)));
    }

    private static async Task SearchAccountsAsync(HttpContext context, AccountCare care)
    {
        (IReadOnlyList<AccountSummary> accounts, bool hasMore) =
            await care.SearchAsync(context.Request.Query["name"].ToString(), context.RequestAborted);
        await JsonExchange.AnswerAsync(
            context,
            new FoundAccounts(accounts, hasMore),
            AdministrationFormat.Default.FoundAccounts);
    }

    /// <summary>For changes that need nothing but the account.</summary>
    private static Task ChangeAccountAsync(HttpContext context, Func<AccountId, Task<AccountActionError>> change)
    {
        return AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.AccountRequest,
            async request => AdministrationProblem.From(await change(new AccountId(request.AccountId))));
    }
}
