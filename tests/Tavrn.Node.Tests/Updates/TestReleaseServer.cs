using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Tavrn.Node.Tests.Updates;

/// <summary>A web server on this machine that offers the files of a folder, in place of the one with the releases.
/// </summary>
internal sealed class TestReleaseServer : IAsyncDisposable
{
    private readonly WebApplication _web;
    private int _requestCount;

    public TestReleaseServer(string folder)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        builder.Logging.ClearProviders();
        _web = builder.Build();
        _web.Use((context, next) =>
        {
            Interlocked.Increment(ref _requestCount);
            return next(context);
        });
        _web.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(folder),
            ServeUnknownFileTypes = true,
        });
    }

    public int RequestCount => _requestCount;

    /// <summary>Where the files are. Only after the start.</summary>
    public Uri Address => new(_web.Urls.Single() + "/");

    public Task StartAsync()
    {
        return _web.StartAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        return _web.DisposeAsync();
    }
}
