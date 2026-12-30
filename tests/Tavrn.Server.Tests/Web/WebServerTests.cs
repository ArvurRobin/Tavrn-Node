using System.Net;
using System.Net.Sockets;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Server.Tests.Web;

public sealed class WebServerTests : IAsyncLifetime
{
    private readonly TemporaryFolder _temporary = new();
    private readonly CancellationTokenSource _stop = new();

    // Without this, a proxy set on the machine would be asked for the local address.
    private readonly HttpClient _browser = new(new SocketsHttpHandler { UseProxy = false });
    private Task<int>? _server;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        int port = TestSettings.WriteWithFreePort(_temporary);
        _browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        _server = ServerHost.RunAsync(new StartOptions(_temporary.Path), _stop.Token);

        await TechnicalLogFile.WaitForAsync(_temporary.Path, "ServerStarted", TestEnd);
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
        using HttpResponseMessage response = await _browser.GetAsync("/", TestEnd);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task HealthCheck_SaysHealthyAndIsNotKeptByBrowsers()
    {
        using HttpResponseMessage response = await _browser.GetAsync("/health", TestEnd);

        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestEnd));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("/missing.html")]
    [InlineData("/..%2Fsettings.json")]
    [InlineData("/%2E%2E/Tavrn.Server.dll")]
    [InlineData("/connect")]
    public async Task UnknownPathsAndFilesOutsideTheWebFolder_AreNotFound(string path)
    {
        using HttpResponseMessage response = await _browser.GetAsync(path, TestEnd);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task HeadersLargerThanTheLimit_AreRefused()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Filler", new string('x', 20_000));

        using HttpResponseMessage response = await _browser.SendAsync(request, TestEnd);

        Assert.Equal(HttpStatusCode.RequestHeaderFieldsTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task ConnectionsAboveTheLimit_AreClosedWithoutFillingTheLog()
    {
        const int MoreThanAllowed = 1_050;
        var visitors = new List<TcpClient>(MoreThanAllowed);
        try
        {
            for (int i = 0; i < MoreThanAllowed; i++)
            {
                var visitor = new TcpClient();
                visitors.Add(visitor);
                await visitor.ConnectAsync(IPAddress.Loopback, _browser.BaseAddress!.Port, TestEnd);
            }

            Assert.True(await IsClosedByServerAsync(visitors[^1]));
        }
        finally
        {
            visitors.ForEach(visitor => visitor.Dispose());
        }

        Assert.DoesNotContain("WARN", TechnicalLogFile.Read(_temporary.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequestLargerThanTheLimit_IsRefused()
    {
        using var content = new ByteArrayContent(new byte[100_000]);

        using HttpResponseMessage response = await _browser.PostAsync("/", content, TestEnd);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<bool> IsClosedByServerAsync(TcpClient visitor)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            return await visitor.GetStream().ReadAsync(new byte[1], timeout.Token) == 0;
        }
        catch (IOException)
        {
            // The Server may also end the connection without a goodbye.
            return true;
        }
    }
}
