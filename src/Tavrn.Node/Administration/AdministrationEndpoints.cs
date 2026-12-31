using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>The part of the REST API for Node Admins.</summary>
internal static class AdministrationEndpoints
{
    private const string ApiPath = "/api/admin";

    public static void MapAdministration(this WebApplication application)
    {
        ApiGate gate = application.Services.GetRequiredService<ApiGate>();
        NodeAdministration node = application.Services.GetRequiredService<NodeAdministration>();
        AccountAdministration accounts = application.Services.GetRequiredService<AccountAdministration>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapGet("", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await node.ReadAsync(context.RequestAborted),
            AdministrationFormat.Default.AdministrationState)));

        api.MapPost("/invites", gate.ForNodeAdmins((context, session) =>
            CreateInviteAsync(context, session, accounts)));
        api.MapPost("/invites/cancel", gate.ForNodeAdmins((context, session) => ChangeAsync(
            context,
            AdministrationFormat.Default.CancelInviteRequest,
            async request => ToError(
                await accounts.CancelInviteAsync(session.Account, request.Id, context.RequestAborted)))));
        api.MapPost("/accounts/approve", gate.ForNodeAdmins((context, session) => ChangeAsync(
            context,
            AdministrationFormat.Default.WaitingAccountRequest,
            async request => ToError(await accounts.ApproveAsync(
                session.Account,
                new AccountId(request.AccountId),
                context.RequestAborted)))));
        api.MapPost("/accounts/refuse", gate.ForNodeAdmins((context, session) => ChangeAsync(
            context,
            AdministrationFormat.Default.WaitingAccountRequest,
            async request => ToError(await accounts.RefuseAsync(
                session.Account,
                new AccountId(request.AccountId),
                context.RequestAborted)))));

        api.MapPost("/sign-up", gate.ForNodeAdmins((context, _) => ChangeAsync(
            context,
            AdministrationFormat.Default.SignUpSettings,
            request => node.SaveSignUpAsync(request, context.RequestAborted))));
        api.MapPost("/legal", gate.ForNodeAdmins((context, _) => ChangeAsync(
            context,
            AdministrationFormat.Default.LegalInformation,
            request => node.SaveLegalAsync(request, context.RequestAborted))));
        api.MapPost("/connections", gate.ForNodeAdmins((context, _) => ChangeAsync(
            context,
            AdministrationFormat.Default.ConnectionLimitRequest,
            request => node.SaveConnectionLimitAsync(request.ConnectionsPerAddress, context.RequestAborted))));
    }

    private static async Task CreateInviteAsync(
        HttpContext context,
        Session session,
        AccountAdministration accounts)
    {
        CreateInviteRequest? request =
            await JsonExchange.ReadAsync(context, AdministrationFormat.Default.CreateInviteRequest);
        if (request is null)
        {
            await RefuseAsync(context, AdministrationError.InvalidRequest);
            return;
        }

        (AccountActionError error, OneTimeCode? code) = await accounts.CreateInviteAsync(
            session.Account,
            request.Username == "" ? null : request.Username,
            context.RequestAborted);

        await (code is null
            ? RefuseAsync(context, ToError(error))
            : JsonExchange.AnswerAsync(
                context,
                new CreatedInvite(code.Reveal()),
                AdministrationFormat.Default.CreatedInvite));
    }

    /// <summary>Reads a request, makes the change and answers without content.</summary>
    private static async Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<AdministrationError>> change)
        where T : class
    {
        T? request = await JsonExchange.ReadAsync(context, format);
        AdministrationError error = request is null ? AdministrationError.InvalidRequest : await change(request);
        if (error != AdministrationError.None)
        {
            await RefuseAsync(context, error);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private static AdministrationError ToError(AccountActionError error)
    {
        return error switch
        {
            AccountActionError.None => AdministrationError.None,
            AccountActionError.NotAllowed => AdministrationError.NotAllowed,
            AccountActionError.InvalidUsername => AdministrationError.InvalidUsername,
            AccountActionError.UsernameTaken => AdministrationError.UsernameTaken,
            _ => AdministrationError.NotFound,
        };
    }

    private static Task RefuseAsync(HttpContext context, AdministrationError error)
    {
        context.Response.StatusCode = error switch
        {
            AdministrationError.NotAllowed => StatusCodes.Status403Forbidden,
            AdministrationError.NotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest,
        };

        return JsonExchange.AnswerAsync(
            context,
            new AdministrationRefusal(error),
            AdministrationFormat.Default.AdministrationRefusal);
    }
}
