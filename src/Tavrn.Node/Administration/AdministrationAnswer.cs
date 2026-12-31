using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>Reads the requests of Node Admins and answers them.</summary>
internal static class AdministrationAnswer
{
    /// <summary>Reads a request, makes the change and answers without content.</summary>
    public static Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<AdministrationError>> change)
        where T : class
    {
        return ChangeAsync(context, format, async request => new AdministrationProblem(await change(request)));
    }

    /// <inheritdoc cref="ChangeAsync{T}(HttpContext, JsonTypeInfo{T}, Func{T, Task{AdministrationError}})" />
    public static async Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<AdministrationProblem>> change)
        where T : class
    {
        T? request = await JsonExchange.ReadAsync(context, format);
        AdministrationProblem problem = request is null
            ? new AdministrationProblem(AdministrationError.InvalidRequest)
            : await change(request);
        if (problem.Error != AdministrationError.None)
        {
            await RefuseAsync(context, problem);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    /// <summary>Reads a request, runs it and sends its answer or the reason why there is none.</summary>
    public static async Task AnswerAsync<TRequest, TAnswer>(
        HttpContext context,
        JsonTypeInfo<TRequest> requestFormat,
        Func<TRequest, Task<(AdministrationProblem Problem, TAnswer? Answer)>> run,
        JsonTypeInfo<TAnswer> answerFormat)
        where TRequest : class
        where TAnswer : class
    {
        TRequest? request = await JsonExchange.ReadAsync(context, requestFormat);
        (AdministrationProblem problem, TAnswer? answer) = request is null
            ? (new AdministrationProblem(AdministrationError.InvalidRequest), null)
            : await run(request);

        await (answer is null
            ? RefuseAsync(context, problem)
            : JsonExchange.AnswerAsync(context, answer, answerFormat));
    }

    private static Task RefuseAsync(HttpContext context, AdministrationProblem problem)
    {
        context.Response.StatusCode = problem.Error switch
        {
            AdministrationError.NotAllowed => StatusCodes.Status403Forbidden,
            AdministrationError.NotFound => StatusCodes.Status404NotFound,
            AdministrationError.TooManyTries => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };

        return JsonExchange.AnswerAsync(
            context,
            new AdministrationRefusal(problem.Error, (int)Math.Ceiling(problem.Wait.TotalSeconds)),
            AdministrationFormat.Default.AdministrationRefusal);
    }
}
