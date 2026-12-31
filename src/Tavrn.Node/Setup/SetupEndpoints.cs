using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Web;

namespace Tavrn.Node.Setup;

/// <summary>The addresses that the setup page uses, and the way to that page.</summary>
internal static class SetupEndpoints
{
    private const string PagePath = "/setup/";
    private const string ApiPath = "/setup/api";

    private static readonly JsonAnswers<SetupError> s_answers = new(SetupError.InvalidRequest, RefuseAsync);

    /// <summary>
    /// Leads visitors of a fresh Node to the setup page, and nobody there any more once the setup is done.
    /// </summary>
    public static void UseSetupPage(this WebApplication application)
    {
        NodeSetup setup = application.Services.GetRequiredService<NodeSetup>();
        application.Use((context, next) =>
        {
            PathString path = context.Request.Path;
            bool isPage = path.StartsWithSegments("/setup") && !path.StartsWithSegments(ApiPath);
            string? target = (setup.IsOpen, isPage) switch
            {
                (true, false) when path == "/" => PagePath,
                (false, true) => "/",
                _ => null,
            };

            if (target is null)
            {
                return next(context);
            }

            // Not kept by browsers, because the answer changes when the setup is done.
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Redirect(target);
            return Task.CompletedTask;
        });
    }

    public static void MapSetup(this WebApplication application)
    {
        NodeSetup setup = application.Services.GetRequiredService<NodeSetup>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapGet("/state", Guarded(context => AnswerStateAsync(context, setup)));
        api.MapPost("/check-code", Guarded(context => s_answers.ChangeAsync(
            context,
            SetupFormat.Default.CheckCodeRequest,
            request => Task.FromResult(setup.CheckCode(request.SetupCode)))));
        api.MapPost("/authenticator", Guarded(context => s_answers.AnswerAsync(
            context,
            SetupFormat.Default.PrepareAuthenticatorRequest,
            request => setup.PrepareAuthenticatorAsync(request, context.RequestAborted),
            SetupFormat.Default.PreparedAuthenticator)));
        api.MapPost("/confirm-authenticator", Guarded(context => s_answers.ChangeAsync(
            context,
            SetupFormat.Default.ConfirmAuthenticatorRequest,
            request => setup.ConfirmAuthenticatorAsync(request, context.RequestAborted))));

        // Runs to its end even if the browser goes away, so that the setup is never left half done.
        api.MapPost("/complete", Guarded(context => s_answers.AnswerAsync(
            context,
            SetupFormat.Default.CompleteSetupRequest,
            request => setup.CompleteAsync(request, CancellationToken.None),
            SetupFormat.Default.CompletedSetup)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return plainHttp.Guard(answer, context => RefuseAsync(context, SetupError.HttpsNeeded));
        }
    }

    private static Task AnswerStateAsync(HttpContext context, NodeSetup setup)
    {
        return setup.IsOpen
            ? JsonExchange.AnswerAsync(context, new SetupState(context.Request.IsHttps), SetupFormat.Default.SetupState)
            : RefuseAsync(context, SetupError.AlreadyDone);
    }

    private static Task RefuseAsync(HttpContext context, SetupError error)
    {
        context.Response.StatusCode = error is SetupError.WrongSetupCode or SetupError.HttpsNeeded
            ? StatusCodes.Status403Forbidden
            : StatusCodes.Status400BadRequest;

        return JsonExchange.AnswerAsync(context, new SetupRefusal(error), SetupFormat.Default.SetupRefusal);
    }
}
