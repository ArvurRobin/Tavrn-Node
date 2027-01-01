using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Exports;
using Tavrn.Node.Storage;
using Tavrn.Node.Web;

namespace Tavrn.Node.Login;

/// <summary>The part of the REST API for the login and the own account.</summary>
internal static class LoginEndpoints
{
    private static readonly JsonAnswers<LoginProblem> s_answers =
        new(new LoginProblem(LoginError.InvalidRequest), ApiGate.RefuseAsync);

    public static void MapLogin(this WebApplication application)
    {
        IServiceProvider services = application.Services;
        ApiGate gate = services.GetRequiredService<ApiGate>();
        NodeLogin login = services.GetRequiredService<NodeLogin>();
        Sessions sessions = services.GetRequiredService<Sessions>();
        OwnAccount account = services.GetRequiredService<OwnAccount>();
        AccountExport export = services.GetRequiredService<AccountExport>();
        OwnEmail email = services.GetRequiredService<OwnEmail>();
        Database database = services.GetRequiredService<Database>();

        application.MapGet("/api/login", gate.ForEveryone(context => AnswerStateAsync(context, database)));
        application.MapPost("/api/login", gate.ForEveryone(context => LogInAsync(context, login)));
        application.MapPost("/api/logout", gate.ForUsers((context, session) =>
            LogOutAsync(context, session, sessions)));

        RouteGroupBuilder own = application.MapGroup("/api/account");
        own.MapGet("", gate.ForUsers(async (context, session) => await JsonExchange.AnswerAsync(
            context,
            await account.ReadAsync(session, context.RequestAborted),
            LoginFormat.Default.AccountState)));
        own.MapPost("/end-sessions", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.EndSessionsRequest,
            request => account.EndSessionsAsync(session, request, context.RequestAborted))));
        own.MapPost("/username", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.ChangeUsernameRequest,
            request => account.ChangeUsernameAsync(session, request, context.RequestAborted))));
        own.MapPost("/password", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.ChangePasswordRequest,
            request => account.ChangePasswordAsync(session, request, context.RequestAborted))));
        own.MapPost("/backup-codes", gate.ForUsers((context, session) => s_answers.AnswerAsync(
            context,
            LoginFormat.Default.NewBackupCodesRequest,
            request => account.ReplaceBackupCodesAsync(session, request, context.RequestAborted),
            LoginFormat.Default.NewBackupCodes)));
        own.MapPost("/prepare-authenticator", gate.ForUsers(async (context, session) => await JsonExchange.AnswerAsync(
            context,
            await account.PrepareAuthenticatorAsync(session, context.RequestAborted),
            LoginFormat.Default.NewAuthenticator)));
        own.MapPost("/authenticator", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.ChangeAuthenticatorRequest,
            request => account.ChangeAuthenticatorAsync(session, request, context.RequestAborted))));
        own.MapPost("/prepare-email", gate.ForUsers((context, session) => s_answers.AnswerAsync(
            context,
            LoginFormat.Default.AddEmailRequest,
            request => email.PrepareAsync(session, request, context.RequestAborted),
            LoginFormat.Default.PreparedEmail)));
        own.MapPost("/email", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.ConfirmEmailRequest,
            request => email.ConfirmAsync(session, request, context.RequestAborted))));
        own.MapPost("/remove-email", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.RemoveEmailRequest,
            request => email.RemoveAsync(session, request, context.RequestAborted))));
        own.MapPost("/delete", gate.ForUsers((context, session) => s_answers.ChangeAsync(
            context,
            LoginFormat.Default.DeleteAccountRequest,
            request => DeleteAccountAsync(context, session, request, account))));
        own.MapPost("/export", gate.ForUsers((context, session) => ExportAsync(context, session, account, export)));
    }

    private static async Task AnswerStateAsync(HttpContext context, Database database)
    {
        string nodeName = await database.ReadAsync(NodeSettingsTable.ReadDisplayName, context.RequestAborted);
        var state = new LoginState(nodeName, context.Request.IsHttps);
        await JsonExchange.AnswerAsync(context, state, LoginFormat.Default.LoginState);
    }

    private static async Task LogInAsync(HttpContext context, NodeLogin login)
    {
        LoginRequest? request = await JsonExchange.ReadAsync(context, LoginFormat.Default.LoginRequest);
        if (request is null)
        {
            await ApiGate.RefuseAsync(context, LoginError.InvalidRequest);
            return;
        }

        // Only used to count tries in memory. It is never stored or logged.
        IPAddress address = context.Connection.RemoteIpAddress ?? IPAddress.None;
        (LoginProblem problem, SessionKey? key) = await login.LogInAsync(request, address, context.RequestAborted);
        if (key is null)
        {
            await ApiGate.RefuseAsync(context, problem);
            return;
        }

        if (request.IsBrowser)
        {
            SessionCookie.Write(context, key);
        }

        var completed = new CompletedLogin(request.IsBrowser ? null : key.Reveal());
        await JsonExchange.AnswerAsync(context, completed, LoginFormat.Default.CompletedLogin);
    }

    private static async Task LogOutAsync(HttpContext context, Session session, Sessions sessions)
    {
        await sessions.EndAsync(session, context.RequestAborted);
        SessionCookie.Remove(context);
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    private static async Task ExportAsync(
        HttpContext context,
        Session session,
        OwnAccount account,
        AccountExport export)
    {
        ExportAccountRequest? request = await JsonExchange.ReadAsync(
            context,
            LoginFormat.Default.ExportAccountRequest);
        if (request is null)
        {
            await ApiGate.RefuseAsync(context, LoginError.InvalidRequest);
            return;
        }

        bool isRunning = await export.TryRunAsync(session.Account, async () =>
        {
            LoginProblem problem = await account.AllowExportAsync(session, request, context.RequestAborted);
            await (problem.Error == LoginError.None
                ? export.SendAsync(context, session.Account)
                : ApiGate.RefuseAsync(context, problem));
        });
        if (!isRunning)
        {
            await ApiGate.RefuseAsync(context, LoginError.TooManyExports);
        }
    }

    private static async Task<LoginProblem> DeleteAccountAsync(
        HttpContext context,
        Session session,
        DeleteAccountRequest request,
        OwnAccount account)
    {
        LoginProblem problem = await account.DeleteAsync(session, request, context.RequestAborted);
        if (problem.Error == LoginError.None)
        {
            SessionCookie.Remove(context);
        }

        return problem;
    }
}
