using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;

namespace Tavrn.Node.Web;

/// <summary>Reads the requests of one part of the REST API, runs them and answers them.</summary>
/// <typeparam name="TProblem">Why a request was refused. Its default value means that there is no problem.</typeparam>
internal sealed class JsonAnswers<TProblem>
    where TProblem : struct
{
    private readonly TProblem _invalidRequest;
    private readonly Func<HttpContext, TProblem, Task> _refuse;

    /// <param name="invalidRequest">The problem of requests that cannot be read.</param>
    /// <param name="refuse">Sends a problem to the page or app.</param>
    public JsonAnswers(TProblem invalidRequest, Func<HttpContext, TProblem, Task> refuse)
    {
        _invalidRequest = invalidRequest;
        _refuse = refuse;
    }

    /// <summary>Reads a request, makes the change and answers without content.</summary>
    public async Task ChangeAsync<TRequest>(
        HttpContext context,
        JsonTypeInfo<TRequest> format,
        Func<TRequest, Task<TProblem>> change)
        where TRequest : class
    {
        TRequest? request = await JsonExchange.ReadAsync(context, format);
        TProblem problem = request is null ? _invalidRequest : await change(request);
        if (!EqualityComparer<TProblem>.Default.Equals(problem, default))
        {
            await _refuse(context, problem);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    /// <summary>Reads a request, runs it and sends its answer, or the reason why there is none.</summary>
    public async Task AnswerAsync<TRequest, TAnswer>(
        HttpContext context,
        JsonTypeInfo<TRequest> requestFormat,
        Func<TRequest, Task<(TProblem Problem, TAnswer? Answer)>> run,
        JsonTypeInfo<TAnswer> answerFormat)
        where TRequest : class
        where TAnswer : class
    {
        TRequest? request = await JsonExchange.ReadAsync(context, requestFormat);
        (TProblem problem, TAnswer? answer) = request is null ? (_invalidRequest, null) : await run(request);
        await (answer is null
            ? _refuse(context, problem)
            : JsonExchange.AnswerAsync(context, answer, answerFormat));
    }
}
