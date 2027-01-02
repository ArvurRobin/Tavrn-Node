using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Login;

/// <summary>Uses the REST API of the finished program, the way the pages and apps do.</summary>
public sealed class RestApiTests : IAsyncLifetime
{
    private static readonly string[] s_adminPaths =
    [
        "invites",
        "invites/cancel",
        "accounts/approve",
        "accounts/refuse",
        "accounts/suspend",
        "accounts/lift-suspension",
        "accounts/reset",
        "accounts/restore",
        "accounts/export",
        "accounts/delete-messages",
        "reports/decide",
        "sign-up",
        "legal",
        "connections",
        "inactivity",
        "mail",
        "mail/test",
        "mail/remove",
        "servers/creation",
        "servers/creators",
        "servers/settings",
        "servers/limit",
        "servers/suspend",
        "servers/lift-suspension",
        "servers/delete",
        "servers/restore",
        "servers/owner",
        "backups",
        "backups/start",
        "backups/recovery-file",
        "updates",
        "updates/check",
        "updates/install",
    ];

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
    [InlineData("POST", "/api/account/username")]
    [InlineData("POST", "/api/account/password")]
    [InlineData("POST", "/api/account/backup-codes")]
    [InlineData("POST", "/api/account/prepare-authenticator")]
    [InlineData("POST", "/api/account/authenticator")]
    [InlineData("POST", "/api/account/prepare-email")]
    [InlineData("POST", "/api/account/email")]
    [InlineData("POST", "/api/account/remove-email")]
    [InlineData("POST", "/api/account/delete")]
    [InlineData("POST", "/api/account/export")]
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
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/accounts", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/servers", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/servers/settings", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/log", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/reports", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/backups", user));
        Assert.Equal(HttpStatusCode.Forbidden, await SendForStatusAsync("GET", "/api/admin/updates", user));
        foreach (string path in s_adminPaths)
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
    public async Task NodeAdmin_ManagesTheServerFromTheSetup()
    {
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        JsonNode server = (await GetAsync("/api/admin/servers?name=tav", admin))["servers"]!.AsArray().Single()!;
        Assert.Equal(("Tavern", "Robin"), ((string)server["name"]!, (string)server["owner"]!));

        string id = (string)server["serverId"]!;
        var suspend = new JsonObject { ["serverId"] = id, ["reason"] = "Test" };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/servers/suspend", admin, suspend));
        var limit = new JsonObject
        {
            ["serverId"] = id,
            ["setting"] = 3,
            ["highest"] = 100,
            ["reason"] = "Test",
        };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/servers/limit", admin, limit));
        limit["highest"] = null;
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/servers/limit", admin, limit));
        var creation = new JsonObject { ["mode"] = "everyone", ["serversPerAccount"] = 2 };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/servers/creation", admin, creation));

        JsonNode settings = await GetAsync("/api/admin/servers/settings", admin);
        Assert.Equal(("everyone", 2), ((string)settings["creationMode"]!, (int)settings["serversPerAccount"]!));
        Assert.Equal(6, settings["settings"]!.AsArray().Count);
        JsonNode log = await GetAsync("/api/admin/log", admin);
        Assert.Equal(
            ["NodeSettingsChanged", "ServerLimitChanged", "ServerLimitChanged", "ServerSuspended"],
            log["entries"]!.AsArray().Select(entry => (string)entry!["action"]!));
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

    [Fact]
    public async Task SuspendedPerson_IsLoggedOutAndReadsTheReason()
    {
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        (string[] codes, long anna) = await SignUpAndApproveAsync("anna", admin);
        string user = await LogInAppAsync("anna", codes[0]);

        var suspension = new JsonObject { ["accountId"] = anna, ["reason"] = "Spam in the lobby" };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/admin/accounts/suspend", admin, suspension));

        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync("GET", "/api/account", user));
        using HttpResponseMessage login = await LogInAsync("anna", codes[1], isBrowser: false);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("Spam in the lobby", (string)(await ReadAsync(login))["reason"]!);
        Assert.DoesNotContain("lobby", _node.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletedAccount_IsLoggedOutAndComesBackWithTheNextLogin()
    {
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        (string[] codes, _) = await SignUpAndApproveAsync("anna", admin);
        string user = await LogInAppAsync("anna", codes[0]);
        var rename = new JsonObject { ["newUsername"] = "anna-b", ["code"] = codes[1] };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/account/username", user, rename));

        var deletion = new JsonObject { ["deletesMessages"] = true, ["code"] = codes[2] };
        using HttpResponseMessage deleted = await SendAsync("POST", "/api/account/delete", user, deletion);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Contains("tavrn", deleted.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync("GET", "/api/account", user));
        using HttpResponseMessage login = await LogInAsync("anna-b", codes[3], isBrowser: false);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        JsonNode refusal = await ReadAsync(login);
        Assert.Equal("accountDeleted", (string)refusal["error"]!);
        var restorableUntil = DateTimeOffset.FromUnixTimeMilliseconds((long)refusal["restorableUntil"]!);
        TimeSpan timeLeft = restorableUntil - TimeProvider.System.GetUtcNow();
        Assert.InRange(timeLeft, TimeSpan.FromDays(29), TimeSpan.FromDays(30));

        var restore = new JsonObject
        {
            ["username"] = "anna-b",
            ["password"] = RunningNode.Password,
            ["code"] = codes[3],
            ["deviceName"] = "Test",
            ["isBrowser"] = false,
            ["restoresAccount"] = true,
        };
        user = (string)(await _node.SendAsync("/api/login", restore, TestEnd))["sessionKey"]!;
        Assert.Equal(HttpStatusCode.OK, await SendForStatusAsync("GET", "/api/account", user));
        Assert.DoesNotContain("anna", _node.ReadLog(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LostLogin_IsResetWithALinkFromAnEmail()
    {
        await using var mailServer = new TestMailServer();
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        (string[] codes, long anna) = await SignUpAndApproveAsync("anna", admin);
        string user = await LogInAppAsync("anna", codes[0]);

        JsonObject mail = CreateMailSettings(mailServer.Port, _backupCodes[1]);
        Assert.Equal(HttpStatusCode.NoContent, await SendForStatusAsync("POST", "/api/admin/mail", admin, mail));

        // Anna confirms her address with the code from the first email.
        var address = new JsonObject { ["email"] = "anna@example.org", ["code"] = codes[1] };
        using HttpResponseMessage prepared = await SendAsync("POST", "/api/account/prepare-email", user, address);
        var confirmation = new JsonObject
        {
            ["ticket"] = (string)(await ReadAsync(prepared))["ticket"]!,
            ["emailCode"] = mailServer.FindCode(),
        };
        Assert.Equal(
            HttpStatusCode.NoContent,
            await SendForStatusAsync("POST", "/api/account/email", user, confirmation));

        // The Node Admin resets her login, and the link goes to her only.
        var reset = new JsonObject { ["accountId"] = anna, ["code"] = _backupCodes[2] };
        using HttpResponseMessage resetAnswer = await SendAsync("POST", "/api/admin/accounts/reset", admin, reset);
        Assert.Equal("""{"code":null,"mail":"sent"}""", await resetAnswer.Content.ReadAsStringAsync(TestEnd));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendForStatusAsync("GET", "/api/account", user));
        Assert.Contains("https://chat.example.org/reset/#code=", mailServer.Messages[^1], StringComparison.Ordinal);

        string[] newCodes = await _node.ChooseNewLoginAsync(mailServer.FindCode(), "a completely new one", TestEnd);

        using HttpResponseMessage oldLogin = await LogInAsync("anna", codes[2], isBrowser: false);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        using HttpResponseMessage newLogin =
            await LogInAsync("anna", newCodes[0], isBrowser: false, "a completely new one");
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.DoesNotContain("example.org", _node.ReadLog(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Invitation_WhoseEmailCannotBeSent_ShowsTheLinkToTheNodeAdmin()
    {
        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        var request = new JsonObject { ["username"] = "", ["email"] = "anna@example.org" };

        using HttpResponseMessage response = await SendAsync("POST", "/api/admin/invites", admin, request);

        JsonNode link = await ReadAsync(response);
        Assert.Equal("notSetUp", (string)link["mail"]!);
        Assert.Equal(19, ((string)link["code"]!).Length);
    }

    [Fact]
    public async Task Export_IsAFileThatNeedsTheSecondFactor()
    {
        string key = await LogInAppAsync("Robin", _backupCodes[0]);
        var wrong = new JsonObject { ["code"] = "000000" };
        Assert.Equal(
            HttpStatusCode.BadRequest,
            await SendForStatusAsync("POST", "/api/account/export", key, wrong));

        var right = new JsonObject { ["code"] = _backupCodes[1] };
        using HttpResponseMessage response = await SendAsync("POST", "/api/account/export", key, right);

        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        using var archive = new ZipArchive(await response.Content.ReadAsStreamAsync(TestEnd));
        using Stream data = archive.GetEntry("data.json")!.Open();
        Assert.Equal("Robin", (string)JsonNode.Parse(data)!["account"]![0]!["username"]!);
    }

    [Fact]
    public async Task PublicReport_ReachesTheNodeAdminWithoutATraceInTheLog()
    {
        Assert.Contains("report", await _node.Browser.GetStringAsync("/report/", TestEnd), StringComparison.Ordinal);
        Assert.True((bool)JsonNode.Parse(await _node.Browser.GetStringAsync("/api/report", TestEnd))!["isOpen"]!);
        var form = new JsonObject
        {
            ["place"] = "Tavern",
            ["reason"] = "It shows my flat.",
            ["name"] = "Carla",
            ["email"] = "",
            ["isHonest"] = true,
        };
        await _node.SendAsync("/api/report", form, TestEnd);

        string admin = await LogInAppAsync("Robin", _backupCodes[0]);
        JsonNode report = (await GetAsync("/api/admin/reports", admin))["reports"]!.AsArray().Single()!;
        Assert.Equal(("Carla", "It shows my flat."), ((string)report["reporter"]!, (string)report["reason"]!));
        var decision = new JsonObject
        {
            ["id"] = (long)report["id"]!,
            ["isUpheld"] = true,
            ["answer"] = "Deleted",
            ["deletesMessage"] = false,
        };
        Assert.Equal(
            HttpStatusCode.OK,
            await SendForStatusAsync("POST", "/api/admin/reports/decide", admin, decision));
        Assert.Empty((await GetAsync("/api/admin/reports", admin))["reports"]!.AsArray());
        Assert.DoesNotContain("flat", _node.ReadLog(), StringComparison.Ordinal);
    }

    private static JsonObject CreateMailSettings(int port, string code)
    {
        return new JsonObject
        {
            ["settings"] = new JsonObject
            {
                ["host"] = "127.0.0.1",
                ["port"] = port,
                ["encryption"] = "none",
                ["username"] = TestMailServer.Username,
                ["sender"] = "node@example.org",
                ["nodeAddress"] = "https://chat.example.org",
            },
            ["password"] = TestMailServer.Password,
            ["code"] = code,
        };
    }

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response)
    {
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestEnd))!;
    }

    private async Task<(string[] BackupCodes, long AccountId)> SignUpAndApproveAsync(string username, string admin)
    {
        string[] codes = await _node.SignUpAsync(username, TestEnd);
        using HttpResponseMessage page = await SendAsync("GET", "/api/admin", admin);
        long account = (long)(await ReadAsync(page))["waitingAccounts"]![0]!["accountId"]!;
        var approval = new JsonObject { ["accountId"] = account };
        await SendForStatusAsync("POST", "/api/admin/accounts/approve", admin, approval);
        return (codes, account);
    }

    private async Task<HttpResponseMessage> LogInAsync(
        string username,
        string code,
        bool isBrowser,
        string password = RunningNode.Password)
    {
        var request = new JsonObject
        {
            ["username"] = username,
            ["password"] = password,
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

    private async Task<JsonNode> GetAsync(string path, string key)
    {
        using HttpResponseMessage response = await SendAsync("GET", path, key);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestEnd))!;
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
