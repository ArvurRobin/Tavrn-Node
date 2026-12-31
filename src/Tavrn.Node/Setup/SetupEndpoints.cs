using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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
        api.MapPost("/check-code", Guarded(context => CheckCodeAsync(context, setup)));
        api.MapPost("/authenticator", Guarded(context => PrepareAuthenticatorAsync(context, setup)));
        api.MapPost("/confirm-authenticator", Guarded(context => ConfirmAuthenticatorAsync(context, setup)));
        api.MapPost("/complete", Guarded(context => CompleteAsync(context, setup)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return context =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return plainHttp.Allows(context) ? answer(context) : RefuseAsync(context, SetupError.HttpsNeeded);
            };
        }
    }

    private static Task AnswerStateAsync(HttpContext context, NodeSetup setup)
    {
        return setup.IsOpen
            ? AnswerAsync(context, new SetupState(context.Request.IsHttps), SetupFormat.Default.SetupState)
            : RefuseAsync(context, SetupError.AlreadyDone);
    }

    private static async Task CheckCodeAsync(HttpContext context, NodeSetup setup)
    {
        CheckCodeRequest? request = await ReadAsync(context, SetupFormat.Default.CheckCodeRequest);
        await ConfirmOrRefuseAsync(
            context,
            request is null ? SetupError.InvalidRequest : setup.CheckCode(request.SetupCode));
    }

    private static async Task PrepareAuthenticatorAsync(HttpContext context, NodeSetup setup)
    {
        PrepareAuthenticatorRequest? request =
            await ReadAsync(context, SetupFormat.Default.PrepareAuthenticatorRequest);

        (SetupError error, PreparedAuthenticator? prepared) = request is null
            ? (SetupError.InvalidRequest, null)
            : await setup.PrepareAuthenticatorAsync(request, context.RequestAborted);

        await (prepared is null
            ? RefuseAsync(context, error)
            : AnswerAsync(context, prepared, SetupFormat.Default.PreparedAuthenticator));
    }

    private static async Task ConfirmAuthenticatorAsync(HttpContext context, NodeSetup setup)
    {
        ConfirmAuthenticatorRequest? request =
            await ReadAsync(context, SetupFormat.Default.ConfirmAuthenticatorRequest);

        await ConfirmOrRefuseAsync(
            context,
            request is null
                ? SetupError.InvalidRequest
                : await setup.ConfirmAuthenticatorAsync(request, context.RequestAborted));
    }

    private static async Task CompleteAsync(HttpContext context, NodeSetup setup)
    {
        CompleteSetupRequest? request = await ReadAsync(context, SetupFormat.Default.CompleteSetupRequest);

        // Runs to its end even if the browser goes away, so that the setup is never left half done.
        (SetupError error, CompletedSetup? completed) = request is null
            ? (SetupError.InvalidRequest, null)
            : await setup.CompleteAsync(request, CancellationToken.None);

        await (completed is null
            ? RefuseAsync(context, error)
            : AnswerAsync(context, completed, SetupFormat.Default.CompletedSetup));
    }

    /// <summary>Returns the request, or nothing if it is not valid JSON of the expected form.</summary>
    private static async Task<T?> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> format)
        where T : class
    {
        // Other websites cannot send this content type to the Node without its permission, which it never gives.
        if (!context.Request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            return await context.Request.ReadFromJsonAsync(format, context.RequestAborted);
        }
        catch (Exception error) when (error is JsonException or IOException)
        {
            // Not JSON, too large, or the visitor left halfway. Without this, strangers could fill the log with errors.
            return null;
        }
    }

    private static Task AnswerAsync<T>(HttpContext context, T answer, JsonTypeInfo<T> format)
    {
        return context.Response.WriteAsJsonAsync(answer, format, contentType: null, context.RequestAborted);
    }

    private static Task ConfirmOrRefuseAsync(HttpContext context, SetupError error)
    {
        if (error != SetupError.None)
        {
            return RefuseAsync(context, error);
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }

    private static Task RefuseAsync(HttpContext context, SetupError error)
    {
        context.Response.StatusCode = error is SetupError.WrongSetupCode or SetupError.HttpsNeeded
            ? StatusCodes.Status403Forbidden
            : StatusCodes.Status400BadRequest;

        return AnswerAsync(context, new SetupRefusal(error), SetupFormat.Default.SetupRefusal);
    }
}
