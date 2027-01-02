using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Tavrn.Node.Administration;
using Tavrn.Node.Files;
using Tavrn.Node.Gateway;
using Tavrn.Node.Identity;
using Tavrn.Node.Legal;
using Tavrn.Node.Login;
using Tavrn.Node.Reports;
using Tavrn.Node.Reset;
using Tavrn.Node.Setup;
using Tavrn.Node.SignUp;

namespace Tavrn.Node.Web;

/// <summary>
/// The Node's one door to the network, shared by all its Servers: the live connection of the apps, the REST API and
/// fixed files, later the Web-App. HTTPS for browsers is added in a later step.
/// </summary>
internal static class WebServer
{
    public const string HealthPath = "/health";

    private const string WebFolderName = "wwwroot";

    // Enough for everything except for uploads, which set their own limit, see FileEndpoints.
    private const int LargestRequestBytes = 64 * 1024;

    // What a connection may keep of its incoming data until the Node gets to it. Normally, that is 1 MB, so a few fast
    // uploads at the same time would fill the memory with data that waits for the disk.
    private const int MostUnreadBytes = 64 * 1024;

    // Browsers send 1 or 2 KB. More only lets strangers fill the memory.
    private const int LargestHeadersBytes = 16 * 1024;

    // Each open connection needs memory, and without a limit strangers could open any number. Live connections of
    // apps do not count here, they have their own limit.
    private const int MostConnections = 1000;

    // Slow or silent visitors give their place back sooner than .NET's 30 and 130 seconds.
    private static readonly TimeSpan s_headersTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_silenceTimeout = TimeSpan.FromSeconds(60);

    public static void AddWebServer(this WebApplicationBuilder builder, int port)
    {
        builder.WebHost.UseKestrelCore()
            .UseKestrelHttpsConfiguration()
            .ConfigureKestrel(kestrel => Configure(kestrel, port))
            .UseSockets(sockets => sockets.MaxReadBufferSize = MostUnreadBytes);

        // Would write one line for each connection above the limit, which is most of all during an attack.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Server.Kestrel.Connections", LogLevel.Error);
        builder.Services.AddRoutingCore();
        builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
    }

    public static void UseWebServer(this WebApplication application, ILogger logger)
    {
        application.UseHealthChecks(HealthPath);
        application.UseDoor();
        application.UseSetupPage();
        application.MapGateway();
        application.MapSetup();
        application.MapSignUp();
        application.MapLogin();
        application.MapFiles();
        application.MapReset();
        application.MapAdministration();
        application.MapPublicReports();
        application.MapLegalPage();

        string folder = Path.Combine(AppContext.BaseDirectory, WebFolderName);
        if (!Directory.Exists(folder))
        {
            // Apps can still connect, so this does not stop the Node.
            NodeLog.WebFilesMissing(logger);
            return;
        }

        // The file provider never leaves its folder and never delivers hidden files.
        var files = new PhysicalFileProvider(folder);
        application.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        application.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            OnPrepareResponse = response => AddProtection(response.Context.Response.Headers),
        });
    }

    /// <summary>
    /// Fails if another program already listens on the port for IPv4. Windows would otherwise let Kestrel open
    /// the same port, and the Node would look started while visitors reach the other program.
    /// </summary>
    /// <exception cref="SocketException">The port is taken.</exception>
    public static void EnsurePortIsFree(int port)
    {
        using var probe = new TcpListener(IPAddress.Any, port);
        probe.Start();
    }

    /// <summary>Tells browsers how to protect visitors of a page. Every page of the Node needs it.</summary>
    public static void AddProtection(IHeaderDictionary headers)
    {
        // Stops browsers from guessing a file type other than the one the Node names.
        headers.XContentTypeOptions = "nosniff";

        // The pages may only load what this Node delivers, and no other website may show them inside its own.
        // Small images inside a page ("data:") are allowed for the QR code of the setup.
        headers.ContentSecurityPolicy =
            "default-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
    }

    /// <summary>Turns everybody away while a new version is being tried.</summary>
    private static void UseDoor(this WebApplication application)
    {
        NodeDoor door = application.Services.GetRequiredService<NodeDoor>();
        application.Use((context, next) =>
        {
            if (door.IsOpen)
            {
                return next(context);
            }

            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Task.CompletedTask;
        });
    }

    private static void Configure(KestrelServerOptions kestrel, int port)
    {
        // Does not tell visitors which software answers.
        kestrel.AddServerHeader = false;
        kestrel.Limits.MaxRequestBodySize = LargestRequestBytes;
        kestrel.Limits.MaxRequestBufferSize = LargestRequestBytes;
        kestrel.Limits.MaxRequestHeadersTotalSize = LargestHeadersBytes;
        kestrel.Limits.MaxConcurrentConnections = MostConnections;
        kestrel.Limits.RequestHeadersTimeout = s_headersTimeout;
        kestrel.Limits.KeepAliveTimeout = s_silenceTimeout;

        ConnectionRule connections = kestrel.ApplicationServices.GetRequiredService<ConnectionRule>();
        NodeCertificate certificate = kestrel.ApplicationServices.GetRequiredService<NodeCertificate>();
        kestrel.ListenAnyIP(
            port,
            listener =>
            {
                listener.Use(next => connection => connections.RunAsync(connection, next));
                listener.UseEncryptionIfAsked(certificate.Certificate);
            });
    }
}
