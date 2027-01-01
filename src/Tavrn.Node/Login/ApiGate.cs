using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Web;

namespace Tavrn.Node.Login;

/// <summary>Lets requests through to the REST API only from people who may make them.</summary>
internal sealed class ApiGate
{
    private const string AppPrefix = "Bearer ";

    private readonly PlainHttpRule _plainHttp;
    private readonly Sessions _sessions;

    public ApiGate(PlainHttpRule plainHttp, Sessions sessions)
    {
        _plainHttp = plainHttp;
        _sessions = sessions;
    }

    /// <summary>For requests that need no login.</summary>
    public RequestDelegate ForEveryone(RequestDelegate answer)
    {
        return _plainHttp.Guard(answer, context => RefuseAsync(context, LoginError.HttpsNeeded));
    }

    /// <summary>For requests of someone who is logged in.</summary>
    public RequestDelegate ForUsers(Func<HttpContext, Session, Task> answer)
    {
        return ForEveryone(async context =>
        {
            (LoginError error, Session? session) = await FindSessionAsync(context);
            await (session is null ? RefuseAsync(context, error) : answer(context, session));
        });
    }

    /// <summary>For requests of a Node Admin.</summary>
    public RequestDelegate ForNodeAdmins(Func<HttpContext, Session, Task> answer)
    {
        return ForUsers((context, session) =>
            session.IsNodeAdmin ? answer(context, session) : RefuseAsync(context, LoginError.NotAllowed));
    }

    public static Task RefuseAsync(HttpContext context, LoginError error)
    {
        return RefuseAsync(context, new LoginProblem(error));
    }

    public static Task RefuseAsync(HttpContext context, LoginProblem problem)
    {
        context.Response.StatusCode = problem.Error switch
        {
            LoginError.NotLoggedIn or LoginError.WrongLogin => StatusCodes.Status401Unauthorized,
            LoginError.HttpsNeeded
                or LoginError.NotAllowed
                or LoginError.WaitingForApproval
                or LoginError.Suspended
                or LoginError.AccountDeleted => StatusCodes.Status403Forbidden,
            LoginError.TooManyTries or LoginError.TooManyExports => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };

        var refusal = new LoginRefusal(
            problem.Error,
            (int)Math.Ceiling(problem.Wait.TotalSeconds),
            problem.Reason,
            problem.RestorableUntil);
        return JsonExchange.AnswerAsync(context, refusal, LoginFormat.Default.LoginRefusal);
    }

    private static bool TryReadAppKey(HttpRequest request, [NotNullWhen(true)] out SessionKey? key)
    {
        string header = request.Headers.Authorization.ToString();
        key = null;
        return header.StartsWith(AppPrefix, StringComparison.OrdinalIgnoreCase)
            && SessionKey.TryRead(header[AppPrefix.Length..], out key);
    }

    /// <summary>
    /// Browsers add the cookie by themselves, also when a page of another program on the same machine sends the
    /// request. They name that page, though, and only the Node's own may change something.
    /// </summary>
    private static bool ComesFromOwnPage(HttpRequest request)
    {
        // A request that only reads is harmless, because browsers do not show the answer to other pages. A WebSocket
        // begins the same way, but any page could use it.
        if (HttpMethods.IsGet(request.Method) && !request.HttpContext.WebSockets.IsWebSocketRequest)
        {
            return true;
        }

        string site = request.Headers["Sec-Fetch-Site"].ToString();
        if (site != "")
        {
            return site == "same-origin";
        }

        // Browsers leave out the header above on pages without HTTPS.
        return Uri.TryCreate(request.Headers.Origin.ToString(), UriKind.Absolute, out Uri? origin)
            && origin.Authority.Equals(request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(LoginError Error, Session? Session)> FindSessionAsync(HttpContext context)
    {
        if (TryReadAppKey(context.Request, out SessionKey? key))
        {
            (Session? appSession, _) = await _sessions.FindAsync(key, context.RequestAborted);
            return (LoginError.NotLoggedIn, appSession);
        }

        if (!SessionCookie.TryRead(context.Request, out key))
        {
            return (LoginError.NotLoggedIn, null);
        }

        if (!ComesFromOwnPage(context.Request))
        {
            return (LoginError.NotAllowed, null);
        }

        (Session? session, bool isRenewed) = await _sessions.FindAsync(key, context.RequestAborted);
        if (isRenewed)
        {
            // Otherwise the browser would forget it 90 days after the login, even if it is used every day.
            SessionCookie.Write(context, key);
        }

        return (LoginError.NotLoggedIn, session);
    }
}
