using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Tavrn.Server.Web;

/// <summary>
/// The Server's one door to the network. For now it delivers fixed files, later the Web-App, and answers the
/// health check. HTTPS, the live connection and uploads are added in later steps.
/// </summary>
internal static class WebServer
{
    public const string HealthPath = "/health";

    private const string WebFolderName = "web";

    // Nothing can be uploaded yet. The limit grows with the features that need more.
    private const long LargestRequestBytes = 64 * 1024;

    public static void AddWebServer(this WebApplicationBuilder builder, int port)
    {
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => Configure(kestrel, port));
        builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
    }

    public static void UseWebServer(this WebApplication application, ILogger logger)
    {
        application.UseHealthChecks(HealthPath);

        string folder = Path.Combine(AppContext.BaseDirectory, WebFolderName);
        if (!Directory.Exists(folder))
        {
            // Apps can still connect, so this does not stop the Server.
            ServerLog.WebFilesMissing(logger);
            return;
        }

        // The file provider never leaves its folder and never delivers hidden files.
        var files = new PhysicalFileProvider(folder);
        application.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        application.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            // Stops browsers from guessing a file type other than the one the Server names.
            OnPrepareResponse = response => response.Context.Response.Headers.XContentTypeOptions = "nosniff",
        });
    }

    private static void Configure(KestrelServerOptions kestrel, int port)
    {
        // Does not tell visitors which software answers.
        kestrel.AddServerHeader = false;
        kestrel.Limits.MaxRequestBodySize = LargestRequestBytes;
        kestrel.ListenAnyIP(port);
    }
}
