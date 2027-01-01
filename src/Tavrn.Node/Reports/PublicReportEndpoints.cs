using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Web;

namespace Tavrn.Node.Reports;

/// <summary>The address that the public form uses. The page itself is a normal file.</summary>
internal static class PublicReportEndpoints
{
    private static readonly JsonAnswers<PublicReportError> s_answers =
        new(PublicReportError.InvalidRequest, RefuseAsync);

    public static void MapPublicReports(this WebApplication application)
    {
        PublicReports reports = application.Services.GetRequiredService<PublicReports>();
        PlainHttpRule plainHttp = application.Services.GetRequiredService<PlainHttpRule>();

        application.MapGet("/api/report", context => JsonExchange.AnswerAsync(
            context,
            new PublicReportState(reports.IsOpen),
            PublicReportFormat.Default.PublicReportState));
        application.MapPost("/api/report", plainHttp.Guard(
            context => s_answers.AnswerAsync(
                context,
                PublicReportFormat.Default.PublicReportRequest,
                request => reports.AddAsync(
                    request,
                    // Only used to count reports in memory. It is never stored or logged.
                    context.Connection.RemoteIpAddress ?? IPAddress.None,
                    context.RequestAborted),
                PublicReportFormat.Default.PublicReportResult),
            context => RefuseAsync(context, PublicReportError.HttpsNeeded)));
    }

    private static Task RefuseAsync(HttpContext context, PublicReportError error)
    {
        context.Response.StatusCode = error switch
        {
            PublicReportError.HttpsNeeded or PublicReportError.NotPublic => StatusCodes.Status403Forbidden,
            PublicReportError.TooManyReports => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };

        return JsonExchange.AnswerAsync(
            context,
            new PublicReportRefusal(error),
            PublicReportFormat.Default.PublicReportRefusal);
    }
}
