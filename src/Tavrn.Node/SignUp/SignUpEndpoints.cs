using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Web;

namespace Tavrn.Node.SignUp;

/// <summary>The addresses that the sign-up page uses. The page itself is a normal file.</summary>
internal static class SignUpEndpoints
{
    private const string ApiPath = "/sign-up/api";

    private static readonly JsonAnswers<SignUpError> s_answers = new(SignUpError.InvalidRequest, RefuseAsync);

    public static void MapSignUp(this WebApplication application)
    {
        NodeSignUp signUp = application.Services.GetRequiredService<NodeSignUp>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapPost("/start", Guarded(context => s_answers.AnswerAsync(
            context,
            SignUpFormat.Default.StartSignUpRequest,
            request => signUp.StartAsync(request, context.Request.IsHttps, context.RequestAborted),
            SignUpFormat.Default.SignUpState)));
        api.MapPost("/authenticator", Guarded(context => s_answers.AnswerAsync(
            context,
            SignUpFormat.Default.PrepareSignUpRequest,
            request => signUp.PrepareAsync(request, FindAddress(context), context.RequestAborted),
            SignUpFormat.Default.PreparedSignUp)));
        api.MapPost("/complete", Guarded(context => s_answers.AnswerAsync(
            context,
            SignUpFormat.Default.CompleteSignUpRequest,
            request => signUp.CompleteAsync(request, FindAddress(context), context.RequestAborted),
            SignUpFormat.Default.CompletedSignUp)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return plainHttp.Guard(answer, context => RefuseAsync(context, SignUpError.HttpsNeeded));
        }
    }

    /// <summary>Only used to count tries in memory. It is never stored or logged.</summary>
    private static IPAddress FindAddress(HttpContext context)
    {
        return context.Connection.RemoteIpAddress ?? IPAddress.None;
    }

    private static Task RefuseAsync(HttpContext context, SignUpError error)
    {
        context.Response.StatusCode = error switch
        {
            SignUpError.HttpsNeeded or SignUpError.InviteNeeded or SignUpError.InvalidInvite =>
                StatusCodes.Status403Forbidden,
            SignUpError.TooManyTries => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };

        return JsonExchange.AnswerAsync(context, new SignUpRefusal(error), SignUpFormat.Default.SignUpRefusal);
    }
}
