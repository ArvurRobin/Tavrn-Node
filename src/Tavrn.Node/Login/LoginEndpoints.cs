using System.Net;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Storage;
using Tavrn.Node.Web;

namespace Tavrn.Node.Login;

/// <summary>The part of the REST API for the login and the own account.</summary>
internal static class LoginEndpoints
{
    public static void MapLogin(this WebApplication application)
    {
        IServiceProvider services = application.Services;
        ApiGate gate = services.GetRequiredService<ApiGate>();
        NodeLogin login = services.GetRequiredService<NodeLogin>();
        Sessions sessions = services.GetRequiredService<Sessions>();
        OwnAccount account = services.GetRequiredService<OwnAccount>();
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
        own.MapPost("/end-sessions", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.EndSessionsRequest,
            request => account.EndSessionsAsync(session, request, context.RequestAborted))));
        own.MapPost("/username", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.ChangeUsernameRequest,
            request => account.ChangeUsernameAsync(session, request, context.RequestAborted))));
        own.MapPost("/password", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.ChangePasswordRequest,
            request => account.ChangePasswordAsync(session, request, context.RequestAborted))));
        own.MapPost("/backup-codes", gate.ForUsers((context, session) =>
            ReplaceBackupCodesAsync(context, session, account)));
        own.MapPost("/prepare-authenticator", gate.ForUsers(async (context, session) => await JsonExchange.AnswerAsync(
            context,
            await account.PrepareAuthenticatorAsync(session, context.RequestAborted),
            LoginFormat.Default.NewAuthenticator)));
        own.MapPost("/authenticator", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.ChangeAuthenticatorRequest,
            request => account.ChangeAuthenticatorAsync(session, request, context.RequestAborted))));
        own.MapPost("/prepare-email", gate.ForUsers((context, session) =>
            PrepareEmailAsync(context, session, email)));
        own.MapPost("/email", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.ConfirmEmailRequest,
            request => email.ConfirmAsync(session, request, context.RequestAborted))));
        own.MapPost("/remove-email", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.RemoveEmailRequest,
            request => email.RemoveAsync(session, request, context.RequestAborted))));
        own.MapPost("/delete", gate.ForUsers((context, session) => ChangeAsync(
            context,
            LoginFormat.Default.DeleteAccountRequest,
            request => DeleteAccountAsync(context, session, request, account))));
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

    private static async Task ReplaceBackupCodesAsync(HttpContext context, Session session, OwnAccount account)
    {
        NewBackupCodesRequest? request =
            await JsonExchange.ReadAsync(context, LoginFormat.Default.NewBackupCodesRequest);

        (LoginProblem problem, NewBackupCodes? codes) = request is null
            ? (new LoginProblem(LoginError.InvalidRequest), null)
            : await account.ReplaceBackupCodesAsync(session, request, context.RequestAborted);

        await (codes is null
            ? ApiGate.RefuseAsync(context, problem)
            : JsonExchange.AnswerAsync(context, codes, LoginFormat.Default.NewBackupCodes));
    }

    private static async Task PrepareEmailAsync(HttpContext context, Session session, OwnEmail email)
    {
        AddEmailRequest? request = await JsonExchange.ReadAsync(context, LoginFormat.Default.AddEmailRequest);

        (LoginProblem problem, PreparedEmail? prepared) = request is null
            ? (new LoginProblem(LoginError.InvalidRequest), null)
            : await email.PrepareAsync(session, request, context.RequestAborted);

        await (prepared is null
            ? ApiGate.RefuseAsync(context, problem)
            : JsonExchange.AnswerAsync(context, prepared, LoginFormat.Default.PreparedEmail));
    }

    /// <summary>Reads a request, makes the change and answers without content.</summary>
    private static async Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<LoginProblem>> change)
        where T : class
    {
        T? request = await JsonExchange.ReadAsync(context, format);
        LoginProblem problem = request is null
            ? new LoginProblem(LoginError.InvalidRequest)
            : await change(request);

        if (problem.Error != LoginError.None)
        {
            await ApiGate.RefuseAsync(context, problem);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
