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

    private static readonly JsonAnswers<ResetError> s_answers = new(ResetError.InvalidRequest, RefuseAsync);

    public static void MapReset(this WebApplication application)
    {
        LoginReset reset = application.Services.GetRequiredService<LoginReset>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapPost("/start", Guarded(context => s_answers.AnswerAsync(
            context,
            ResetFormat.Default.ResetCodeRequest,
            request => reset.StartAsync(request, context.Request.IsHttps, context.RequestAborted),
            ResetFormat.Default.ResetState)));
        api.MapPost("/authenticator", Guarded(context => s_answers.AnswerAsync(
            context,
            ResetFormat.Default.ResetCodeRequest,
            request => reset.PrepareAsync(request, context.RequestAborted),
            ResetFormat.Default.PreparedLogin)));
        api.MapPost("/complete", Guarded(context => s_answers.AnswerAsync(
            context,
            ResetFormat.Default.CompleteResetRequest,
            request => reset.CompleteAsync(request, context.RequestAborted),
            ResetFormat.Default.CompletedReset)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return plainHttp.Guard(answer, context => RefuseAsync(context, ResetError.HttpsNeeded));
        }
    }

    private static Task RefuseAsync(HttpContext context, ResetError error)
    {
        context.Response.StatusCode = error is ResetError.HttpsNeeded or ResetError.InvalidCode
            ? StatusCodes.Status403Forbidden
            : StatusCodes.Status400BadRequest;
        return JsonExchange.AnswerAsync(context, new ResetRefusal(error), ResetFormat.Default.ResetRefusal);
    }
}
