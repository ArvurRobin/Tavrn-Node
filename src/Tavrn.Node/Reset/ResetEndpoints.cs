using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Web;

namespace Tavrn.Node.Reset;

/// <summary>The addresses that the page for a new login uses. The page itself is a normal file.</summary>
internal static class ResetEndpoints
{
    private const string ApiPath = "/reset/api";

    public static void MapReset(this WebApplication application)
    {
        LoginReset reset = application.Services.GetRequiredService<LoginReset>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapPost("/start", Guarded(context => AnswerAsync(
            context,
            ResetFormat.Default.ResetCodeRequest,
            request => reset.StartAsync(request, context.Request.IsHttps, context.RequestAborted),
            ResetFormat.Default.ResetState)));
        api.MapPost("/authenticator", Guarded(context => AnswerAsync(
            context,
            ResetFormat.Default.ResetCodeRequest,
            request => reset.PrepareAsync(request, context.RequestAborted),
            ResetFormat.Default.PreparedLogin)));
        api.MapPost("/complete", Guarded(context => AnswerAsync(
            context,
            ResetFormat.Default.CompleteResetRequest,
            request => reset.CompleteAsync(request, context.RequestAborted),
            ResetFormat.Default.CompletedReset)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return context =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return plainHttp.Allows(context) ? answer(context) : RefuseAsync(context, ResetError.HttpsNeeded);
            };
        }
    }

    /// <summary>Reads a request, runs the step and sends its answer or the reason why there is none.</summary>
    private static async Task AnswerAsync<TRequest, TAnswer>(
        HttpContext context,
        JsonTypeInfo<TRequest> requestFormat,
        Func<TRequest, Task<(ResetError Error, TAnswer? Answer)>> step,
        JsonTypeInfo<TAnswer> answerFormat)
        where TRequest : class
        where TAnswer : class
    {
        TRequest? request = await JsonExchange.ReadAsync(context, requestFormat);
        (ResetError error, TAnswer? answer) = request is null
            ? (ResetError.InvalidRequest, null)
            : await step(request);

        await (answer is null
            ? RefuseAsync(context, error)
            : JsonExchange.AnswerAsync(context, answer, answerFormat));
    }

    private static Task RefuseAsync(HttpContext context, ResetError error)
    {
        context.Response.StatusCode = error is ResetError.HttpsNeeded or ResetError.InvalidCode
            ? StatusCodes.Status403Forbidden
            : StatusCodes.Status400BadRequest;
        return JsonExchange.AnswerAsync(context, new ResetRefusal(error), ResetFormat.Default.ResetRefusal);
    }
}
