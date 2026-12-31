using System.Net;
using System.Text.Json.Serialization.Metadata;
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

    public static void MapSignUp(this WebApplication application)
    {
        NodeSignUp signUp = application.Services.GetRequiredService<NodeSignUp>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        RouteGroupBuilder api = application.MapGroup(ApiPath);
        api.MapPost("/start", Guarded(context => StartAsync(context, signUp)));
        api.MapPost("/authenticator", Guarded(context => PrepareAsync(context, signUp)));
        api.MapPost("/complete", Guarded(context => CompleteAsync(context, signUp)));

        RequestDelegate Guarded(RequestDelegate answer)
        {
            return context =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return plainHttp.Allows(context) ? answer(context) : RefuseAsync(context, SignUpError.HttpsNeeded);
            };
        }
    }

    private static async Task StartAsync(HttpContext context, NodeSignUp signUp)
    {
        StartSignUpRequest? request =
            await JsonExchange.ReadAsync(context, SignUpFormat.Default.StartSignUpRequest);

        (SignUpError error, SignUpState? state) = request is null
            ? (SignUpError.InvalidRequest, null)
            : await signUp.StartAsync(request, context.Request.IsHttps, context.RequestAborted);

        await AnswerOrRefuseAsync(context, state, error, SignUpFormat.Default.SignUpState);
    }

    private static async Task PrepareAsync(HttpContext context, NodeSignUp signUp)
    {
        PrepareSignUpRequest? request =
            await JsonExchange.ReadAsync(context, SignUpFormat.Default.PrepareSignUpRequest);

        (SignUpError error, PreparedSignUp? prepared) = request is null
            ? (SignUpError.InvalidRequest, null)
            : await signUp.PrepareAsync(request, FindAddress(context), context.RequestAborted);

        await AnswerOrRefuseAsync(context, prepared, error, SignUpFormat.Default.PreparedSignUp);
    }

    private static async Task CompleteAsync(HttpContext context, NodeSignUp signUp)
    {
        CompleteSignUpRequest? request =
            await JsonExchange.ReadAsync(context, SignUpFormat.Default.CompleteSignUpRequest);

        (SignUpError error, CompletedSignUp? completed) = request is null
            ? (SignUpError.InvalidRequest, null)
            : await signUp.CompleteAsync(request, FindAddress(context), context.RequestAborted);

        await AnswerOrRefuseAsync(context, completed, error, SignUpFormat.Default.CompletedSignUp);
    }

    /// <summary>Only used to count tries in memory. It is never stored or logged.</summary>
    private static IPAddress FindAddress(HttpContext context)
    {
        return context.Connection.RemoteIpAddress ?? IPAddress.None;
    }

    private static Task AnswerOrRefuseAsync<T>(
        HttpContext context,
        T? answer,
        SignUpError error,
        JsonTypeInfo<T> format)
        where T : class
    {
        return answer is null
            ? RefuseAsync(context, error)
            : JsonExchange.AnswerAsync(context, answer, format);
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
