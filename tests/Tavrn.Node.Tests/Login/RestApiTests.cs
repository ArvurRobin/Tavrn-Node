using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Tavrn.Node.Tests.Login;

/// <summary>Uses the REST API of the finished program, the way the pages and apps do.</summary>
public sealed class RestApiTests : IAsyncLifetime
{
    private readonly RunningNode _node = new();
    private string[] _backupCodes = [];

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
        _backupCodes = await _node.SetUpAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _node.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task App_GetsAKeyThatWorksUntilTheLogout()
    {
        string key = await LogInAppAsync("Robin", _backupCodes[0]);

        using HttpResponseMessage account = await SendAsync("GET", "/api/account", key);
        JsonNode state = JsonNode.Parse(await account.Content.ReadAsStringAsync(TestEnd))!;
        Assert.Equal("Robin", (string)state["username"]!);
        Assert.True((bool)state["isNodeAdmin"]!);
        Assert.Equal(9, (int)state["backupCodeCount"]!);

        Assert.Equal(HttpStatusCode.NoContent, await SendForStatusAsync("POST", "/api/logout", key));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync("GET", "/api/account", key));
    }

    [Fact]
    public async Task Browser_GetsACookieThatScriptsCannotReadAndNoKey()
    {
        using HttpResponseMessage response = await LogInAsync("Robin", _backupCodes[0], isBrowser: true);

        string cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"sessionKey\":null", await response.Content.ReadAsStringAsync(TestEnd));
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "same-origin", HttpStatusCode.NoContent)]
    [InlineData("Sec-Fetch-Site", "same-site", HttpStatusCode.Forbidden)]
    [InlineData("Sec-Fetch-Site", "cross-site", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "http://127.0.0.1:1", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "null", HttpStatusCode.Forbidden)]
    [InlineData("Origin", "own", HttpStatusCode.NoContent)]
    [InlineData("X-Nothing", "", HttpStatusCode.Forbidden)]
    public async Task RequestWithCookie_OnlyWorksFromTheOwnPages(string header, string value, HttpStatusCode status)
    {
        using HttpResponseMessage login = await LogInAsync("Robin", _backupCodes[0], isBrowser: true);
        string cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/logout");
        request.Headers.Add("Cookie", cookie);
        string ownOrigin = _node.Browser.BaseAddress!.GetLeftPart(UriPartial.Authority);
        request.Headers.Add(header, value == "own" ? ownOrigin : value);
        using HttpResponseMessage response = await _node.Browser.SendAsync(request, TestEnd);

        Assert.Equal(status, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/account")]
    [InlineData("POST", "/api/logout")]
    [InlineData("POST", "/api/account/end-sessions")]
    [InlineData("POST", "/api/account/password")]
    [InlineData("POST", "/api/account/backup-codes")]
    [InlineData("POST", "/api/account/prepare-authenticator")]
    [InlineData("POST", "/api/account/authenticator")]
    [InlineData("GET", "/api/admin")]
    public async Task Everything_WithoutLogin_IsRefused(string method, string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync(method, path, key: null));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync(method, path, "wrong"));
    }

    [Fact]
    public async Task NodeAdmin_ApprovesAnAccountThatThenLogsInButIsNoNodeAdmin()
    {
        string[] codes = await _node.SignUpAsync("anna", TestEnd);
        using HttpResponseMessage early = await LogInAsync("anna", codes[0], isBrowser: false);
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);

        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        using HttpResponseMessage page = await SendAsync("GET", "/api/admin", admin);
        JsonNode state = JsonNode.Parse(await page.Content.ReadAsStringAsync(TestEnd))!;
        var approval = new JsonObject { ["accountId"] = (long)state["waitingAccounts"]![0]!["accountId"]! };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/accounts/approve", admin, approval));

        string user = await LogInAppAsync("anna", codes[0]);
        Assert.Equal(HttpStatusCode.OK, await SendForStatusAsync("GET", "/api/account", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin", user));
        foreach (string path in (string[])
            ["invites", "invites/cancel", "accounts/approve", "accounts/refuse", "sign-up", "legal", "connections"])
        {
            Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("POST", $"/api/admin/{path}", user));
        }
    }

    [Fact]
    public async Task NodeAdmin_ChangesTheLegalPage()
    {
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        var legal = new JsonObject
        {
            ["operatorName"] = "New Group",
            ["postalAddress"] = "Street 2",
            ["email"] = "new@example.org",
            ["morePrivacy"] = "",
            ["rules"] = "Be kinder.",
        };

        Assert.Equal(HttpStatusCode.NoContent, await SendForStatusAsync("POST", "/api/admin/legal", admin, legal));

        Assert.Contains("Be kinder.", await _node.Browser.GetStringAsync("/legal", TestEnd));
    }

    [Fact]
    public async Task WrongLogins_NameTheWaitAndLeaveNoTraceInTheLog()
    {
        for (int count = 0; count < 5; count++)
        {
            using HttpResponseMessage wrong = await LogInAsync("Robin", "000000", isBrowser: false);
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using HttpResponseMessage refused = await LogInAsync("Robin", _backupCodes[0], isBrowser: false);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        JsonNode refusal = JsonNode.Parse(await refused.Content.ReadAsStringAsync(TestEnd))!;
        Assert.InRange((int)refusal["waitSeconds"]!, 1, 30);
        string log = _node.ReadLog();
        Assert.DoesNotContain("robin", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("127.0.0.1", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_AsAFormOfAnotherWebsiteOrThroughAProxyWithoutHttps_IsRefused()
    {
        using var form = new StringContent("{}", Encoding.UTF8, "text/plain");
        using HttpResponseMessage fromForm = await _node.Browser.PostAsync("/api/login", form, TestEnd);
        Assert.Equal(HttpStatusCode.BadRequest, fromForm.StatusCode);

        _node.Browser.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");
        using HttpResponseMessage throughProxy = await LogInAsync("Robin", _backupCodes[0], isBrowser: true);
        Assert.Equal(HttpStatusCode.Forbidden, throughProxy.StatusCode);
    }

    private async Task<HttpResponseMessage> LogInAsync(string username, string code, bool isBrowser)
    {
        var request = new JsonObject
        {
            ["username"] = username,
            ["password"] = RunningNode.Password,
            ["code"] = code,
            ["deviceName"] = "Test",
            ["isBrowser"] = isBrowser,
        };
        return await _node.Browser.PostAsJsonAsync("/api/login", request, TestEnd);
    }

    private async Task<string> LogInAppAsync(string username, string code)
    {
        using HttpResponseMessage response = await LogInAsync(username, code, isBrowser: false);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        return (string)JsonNode.Parse(await response.Content.ReadAsStringAsync(TestEnd))!["sessionKey"]!;
    }

    private async Task<HttpResponseMessage> SendAsync(
        string method,
        string path,
        string? key,
        JsonObject? content = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Content = method == "POST" ? JsonContent.Create(content ?? []) : null;
        if (key is not null)
        {
            request.Headers.Add("Authorization", "Bearer " + key);
        }

        return await _node.Browser.SendAsync(request, TestEnd);
    }

    private async Task<HttpStatusCode> SendForStatusAsync(
        string method,
        string path,
        string? key,
        JsonObject? content = null)
    {
        using HttpResponseMessage response = await SendAsync(method, path, key, content);
        return response.StatusCode;
    }
}
