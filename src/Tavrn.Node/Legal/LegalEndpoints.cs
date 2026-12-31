using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Web;

namespace Tavrn.Node.Legal;

/// <summary>Delivers the legal information page to everyone, also without an account and without HTTPS.</summary>
internal static class LegalEndpoints
{
    private const string PagePath = "/legal";

    public static void MapLegalPage(this WebApplication application)
    {
        LegalPage page = application.Services.GetRequiredService<LegalPage>();
        application.MapGet(PagePath, (RequestDelegate)(context => DeliverAsync(context, page)));
    }

    private static async Task DeliverAsync(HttpContext context, LegalPage page)
    {
        ReadOnlyMemory<byte> html = page.Html;
        WebServer.AddProtection(context.Response.Headers);

        // Browsers ask again each time, so nobody reads an outdated contact.
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength = html.Length;
        await context.Response.Body.WriteAsync(html, context.RequestAborted);
    }
}
