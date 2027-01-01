using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tavrn.Node.Accounts;
using Tavrn.Node.Exports;
using Tavrn.Node.Login;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>The part of the REST API for the data of people who cannot log in any more.</summary>
internal static class AccountDataEndpoints
{
    public static void MapAccountData(
        this RouteGroupBuilder api,
        ApiGate gate,
        AccountDataAdministration data,
        AccountExport export)
    {
        api.MapPost("/accounts/export", gate.ForNodeAdmins((context, session) =>
            ExportAsync(context, session, data, export)));
        api.MapPost("/accounts/delete-messages", gate.ForNodeAdmins((context, session) =>
            AdministrationAnswer.ChangeAsync(
                context,
                AdministrationFormat.Default.ConfirmedAccountRequest,
                request => data.DeleteMessagesAsync(session.Account, request, context.RequestAborted))));
    }

    private static async Task ExportAsync(
        HttpContext context,
        Session session,
        AccountDataAdministration data,
        AccountExport export)
    {
        ConfirmedAccountRequest? request = await JsonExchange.ReadAsync(
            context,
            AdministrationFormat.Default.ConfirmedAccountRequest);
        if (request is null)
        {
            await AdministrationAnswer.RefuseAsync(
                context,
                new AdministrationProblem(AdministrationError.InvalidRequest));
            return;
        }

        var account = new AccountId(request.AccountId);
        bool isRunning = await export.TryRunAsync(account, async () =>
        {
            AdministrationProblem problem =
                await data.AllowExportAsync(session.Account, request, context.RequestAborted);
            await (problem.Error == AdministrationError.None
                ? export.SendAsync(context, account)
                : AdministrationAnswer.RefuseAsync(context, problem));
        });
        if (!isRunning)
        {
            await AdministrationAnswer.RefuseAsync(
                context,
                new AdministrationProblem(AdministrationError.TooManyExports));
        }
    }
}
