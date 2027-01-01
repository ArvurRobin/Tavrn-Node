using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>Reads the requests of Node Admins and answers them.</summary>
internal static class AdministrationAnswer
{
    private static readonly JsonAnswers<AdministrationProblem> s_answers =
        new(new AdministrationProblem(AdministrationError.InvalidRequest), RefuseAsync);

    /// <inheritdoc cref="JsonAnswers{TProblem}.ChangeAsync" />
    public static Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<AdministrationError>> change)
        where T : class
    {
        return ChangeAsync(context, format, async request => new AdministrationProblem(await change(request)));
    }

    /// <inheritdoc cref="JsonAnswers{TProblem}.ChangeAsync" />
    public static Task ChangeAsync<T>(
        HttpContext context,
        JsonTypeInfo<T> format,
        Func<T, Task<AdministrationProblem>> change)
        where T : class
    {
        return s_answers.ChangeAsync(context, format, change);
    }

    /// <inheritdoc cref="JsonAnswers{TProblem}.AnswerAsync" />
    public static Task AnswerAsync<TRequest, TAnswer>(
        HttpContext context,
        JsonTypeInfo<TRequest> requestFormat,
        Func<TRequest, Task<(AdministrationProblem Problem, TAnswer? Answer)>> run,
        JsonTypeInfo<TAnswer> answerFormat)
        where TRequest : class
        where TAnswer : class
    {
        return s_answers.AnswerAsync(context, requestFormat, run, answerFormat);
    }

    /// <summary>Answers a request without any content.</summary>
    public static Task FinishAsync(HttpContext context, AdministrationError error)
    {
        if (error != AdministrationError.None)
        {
            return RefuseAsync(context, new AdministrationProblem(error));
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return Task.CompletedTask;
    }

    public static Task RefuseAsync(HttpContext context, AdministrationProblem problem)
    {
        context.Response.StatusCode = problem.Error switch
        {
            AdministrationError.NotAllowed => StatusCodes.Status403Forbidden,
            AdministrationError.NotFound => StatusCodes.Status404NotFound,
            AdministrationError.TooManyTries or AdministrationError.TooManyExports =>
                StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };

        return JsonExchange.AnswerAsync(
            context,
            new AdministrationRefusal(problem.Error, (int)Math.Ceiling(problem.Wait.TotalSeconds)),
            AdministrationFormat.Default.AdministrationRefusal);
    }
}
