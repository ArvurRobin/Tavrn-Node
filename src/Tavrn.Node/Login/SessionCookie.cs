using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>Keeps the session key in a browser, where the scripts of a page cannot read it.</summary>
internal static class SessionCookie
{
    private const string PlainName = "tavrn-session";

    // Browsers accept this name only over HTTPS and from this Node itself, so nobody on the way can slip in another.
    private const string EncryptedName = "__Host-" + PlainName;

    public static bool TryRead(HttpRequest request, [NotNullWhen(true)] out SessionKey? key)
    {
        return SessionKey.TryRead(request.Cookies[NameFor(request)], out key);
    }

    public static void Write(HttpContext context, SessionKey key)
    {
        context.Response.Cookies.Append(
            NameFor(context.Request),
            key.Reveal(),
            CreateOptions(context.Request, Sessions.Lifetime));
    }

    public static void Remove(HttpContext context)
    {
        context.Response.Cookies.Delete(NameFor(context.Request), CreateOptions(context.Request, lifetime: null));
    }

    private static string NameFor(HttpRequest request)
    {
        return request.IsHttps ? EncryptedName : PlainName;
    }

    private static CookieOptions CreateOptions(HttpRequest request, TimeSpan? lifetime)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = request.IsHttps,
            // Browsers do not send it when another website links to the Node or sends a request.
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = lifetime,
        };
    }
}
