using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;

namespace Tavrn.Node.Web;

/// <summary>How the Node talks with the scripts of its own pages: they send JSON and get JSON back.</summary>
internal static class JsonExchange
{
    /// <summary>Returns the request, or nothing if it is not valid JSON of the expected form.</summary>
    public static async Task<T?> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> format)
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

    public static Task AnswerAsync<T>(HttpContext context, T answer, JsonTypeInfo<T> format)
    {
        return context.Response.WriteAsJsonAsync(answer, format, contentType: null, context.RequestAborted);
    }
}
