using System.Net;
using System.Net.Sockets;
using System.Text;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Web;

public sealed class WebServerTests : IAsyncLifetime
{
    private readonly TemporaryFolder _temporary = new();
    private readonly CancellationTokenSource _stop = new();

    // Without this, a proxy set on the machine would be asked for the local address.
    private readonly HttpClient _browser = new(new SocketsHttpHandler { UseProxy = false });
    private Task<int>? _node;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        int port = TestSettings.WriteWithFreePort(_temporary);
        _browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        _node = NodeHost.RunAsync(new StartOptions(_temporary.Path), _stop.Token);

        await TechnicalLogFile.WaitForAsync(_temporary.Path, "NodeStarted", TestEnd);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _node!;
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
    public async Task LegalPage_IsProtectedLikeEveryPage()
    {
        using HttpResponseMessage response = await _browser.GetAsync("/legal", TestEnd);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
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
    [InlineData("/%2E%2E/Tavrn.Node.dll")]
    [InlineData("/unknown")]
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

            Assert.True(await IsClosedByNodeAsync(visitors[^1]));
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
        using var content = new StringContent(new string(' ', 100_000), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await _browser.PostAsync("/setup/api/check-code", content, TestEnd);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("ERROR", TechnicalLogFile.Read(_temporary.Path), StringComparison.Ordinal);
    }

    [Fact]
    public async Task VisitorWhoLeavesInTheMiddleOfARequest_IsNotAnErrorInTheLog()
    {
        using (var visitor = new TcpClient())
        {
            await visitor.ConnectAsync(IPAddress.Loopback, _browser.BaseAddress!.Port, TestEnd);
            byte[] beginning = Encoding.ASCII.GetBytes(
                "POST /setup/api/check-code HTTP/1.1\r\nHost: localhost\r\nContent-Type: application/json\r\n"
                + "Content-Length: 100\r\n\r\n{");
            await visitor.GetStream().WriteAsync(beginning, TestEnd);
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestEnd);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(300), TestEnd);

        Assert.DoesNotContain("ERROR", TechnicalLogFile.Read(_temporary.Path), StringComparison.Ordinal);
    }

    private static async Task<bool> IsClosedByNodeAsync(TcpClient visitor)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            return await visitor.GetStream().ReadAsync(new byte[1], timeout.Token) == 0;
        }
        catch (IOException)
        {
            // The Node may also end the connection without a goodbye.
            return true;
        }
    }
}
