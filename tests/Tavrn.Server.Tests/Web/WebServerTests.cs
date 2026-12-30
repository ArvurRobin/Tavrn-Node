using System.Net;
using Xunit;

namespace Tavrn.Server.Tests.Web;

public sealed class WebServerTests : IAsyncLifetime
{
    private readonly TemporaryFolder _temporary = new();
    private readonly CancellationTokenSource _stop = new();

    // Without this, a proxy set on the machine would be asked for the local address.
    private readonly HttpClient _browser = new(new SocketsHttpHandler { UseProxy = false });
    private Task<int>? _server;

    public async ValueTask InitializeAsync()
    {
        int port = _temporary.WriteSettingsWithFreePort();
        _browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        _server = ServerHost.RunAsync(new StartOptions(_temporary.Path), _stop.Token);

        while (!Directory.EnumerateFiles(_temporary.Path, "*.log", SearchOption.AllDirectories).Any(IsStarted))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _server!;
        _browser.Dispose();
        _stop.Dispose();
        _temporary.Dispose();
    }

    [Fact]
    public async Task StartPage_IsDeliveredAsHtmlWithoutNamingTheSoftware()
    {
        using HttpResponseMessage response = await _browser.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task HealthCheck_SaysHealthyAndIsNotKeptByBrowsers()
    {
        using HttpResponseMessage response = await _browser.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("/missing.html")]
    [InlineData("/..%2Fsettings.json")]
    [InlineData("/%2E%2E/Tavrn.Server.dll")]
    [InlineData("/connect")]
    public async Task UnknownPathsAndFilesOutsideTheWebFolder_AreNotFound(string path)
    {
        using HttpResponseMessage response = await _browser.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RequestLargerThanTheLimit_IsRefused()
    {
        using var content = new ByteArrayContent(new byte[100_000]);

        using HttpResponseMessage response = await _browser.PostAsync("/", content, TestContext.Current.CancellationToken);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    private static bool IsStarted(string logFile)
    {
        using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Contains("ServerStarted", StringComparison.Ordinal);
    }
}
