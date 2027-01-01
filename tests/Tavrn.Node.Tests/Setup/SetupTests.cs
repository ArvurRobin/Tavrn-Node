using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using OtpNet;
using Tavrn.Hosting.Security;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Setup;

/// <summary>Walks through the setup of the finished program, the way the setup page does.</summary>
public sealed class SetupTests : IAsyncLifetime
{
    private const string RecoveryPassword = "another long password";

    private readonly TemporaryFolder _temporary = new();

    // Without the first setting, a proxy set on the machine would be asked for the local address.
    private readonly HttpClient _browser =
        new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false });

    private NodeProgram? _node;
    private string _setupCode = "";

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private string SetupCodeFile => _temporary.File("setup-code.txt");

    public async ValueTask InitializeAsync()
    {
        int port = TestSettings.WriteWithFreePort(_temporary);
        _browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        _node = NodeProgram.Start(_temporary.Path);
        await _node.WaitForLogAsync("NodeStarted", TestEnd);
        _setupCode = await File.ReadAllTextAsync(SetupCodeFile, TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _node!.Dispose();
        _browser.Dispose();
        _temporary.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task FreshNode_LeadsToTheSetupPage()
    {
        using HttpResponseMessage start = await _browser.GetAsync("/", TestEnd);
        using HttpResponseMessage page = await _browser.GetAsync("/setup/", TestEnd);

        Assert.Equal("/setup/", start.Headers.Location?.ToString());
        string html = await page.Content.ReadAsStringAsync(TestEnd);
        Assert.Contains("Set up your Tavrn Node", html, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", page.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task WholeSetup_CreatesTheNodeAdminAndClosesForGood()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("check-code", Request())).Status);
        await PrepareAndConfirmAuthenticatorAsync();

        (HttpStatusCode status, JsonNode? completed) = await SendAsync("complete", Request());

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(10, completed!["backupCodes"]!.AsArray().Select(code => (string)code!).Distinct().Count());
        byte[] recoveryFile = Encoding.UTF8.GetBytes((string)completed["recoveryFile"]!);
        RecoveryFileProblem problem = RecoveryFile.TryOpen(recoveryFile, RecoveryPassword, out RecoveryKeys? keys);
        Assert.Equal(RecoveryFileProblem.None, problem);
        keys!.Dispose();
        await AssertClosedAsync();

        await RestartAsync();
        await AssertClosedAsync();
    }

    [Fact]
    public async Task Complete_WithoutAConfirmedAuthenticator_IsRefused()
    {
        Assert.Equal("wrongAuthenticatorCode", await SendAndFailAsync("complete", Request()));

        await SendAsync("authenticator", Request());
        Assert.Equal("wrongAuthenticatorCode", await SendAndFailAsync("complete", Request()));

        // A new authenticator replaces the confirmed one, which then counts no longer.
        await PrepareAndConfirmAuthenticatorAsync();
        await SendAsync("authenticator", Request());
        Assert.Equal("wrongAuthenticatorCode", await SendAndFailAsync("complete", Request()));
    }

    [Theory]
    [InlineData("nodeName", " ", "invalidNodeName")]
    [InlineData("serverName", "a b", "invalidServerName")]
    [InlineData("username", "a b", "invalidUsername")]
    [InlineData("password", "too short", "invalidPassword")]
    [InlineData("recoveryPassword", "too short", "invalidRecoveryPassword")]
    [InlineData("setupCode", "0000-0000-0000-0000", "wrongSetupCode")]
    [InlineData("password", null, "invalidRequest")]
    public async Task Complete_WithAWrongValue_IsRefusedAndStaysOpen(string field, string? value, string error)
    {
        await PrepareAndConfirmAuthenticatorAsync();
        JsonObject request = Request();
        request[field] = value;

        Assert.Equal(error, await SendAndFailAsync("complete", request));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync("complete", Request())).Status);
    }

    [Theory]
    [InlineData("check-code")]
    [InlineData("authenticator")]
    [InlineData("confirm-authenticator")]
    [InlineData("complete")]
    public async Task EveryStep_WithAWrongSetupCode_IsRefused(string step)
    {
        JsonObject request = Request();
        request["setupCode"] = "0000-0000-0000-0000";

        Assert.Equal("wrongSetupCode", await SendAndFailAsync(step, request));
    }

    [Theory]
    [InlineData("state")]
    [InlineData("check-code")]
    [InlineData("authenticator")]
    [InlineData("confirm-authenticator")]
    [InlineData("complete")]
    public async Task EveryStep_ThroughAProxyWithoutHttps_IsRefused(string step)
    {
        _browser.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");

        Assert.Equal("httpsNeeded", await SendAndFailAsync(step, step == "state" ? null : Request()));
    }

    [Fact]
    public async Task Complete_WithWrongLegalInformation_IsRefused()
    {
        await PrepareAndConfirmAuthenticatorAsync();
        JsonObject request = Request();
        request["legal"]!["email"] = "not an address";

        Assert.Equal("invalidLegalInformation", await SendAndFailAsync("complete", request));
    }

    [Theory]
    [InlineData("mode", "open", "legalInformationIncomplete")]
    [InlineData("mode", 7, "invalidSignUpSettings")]
    [InlineData("mode", "everyone", "invalidRequest")]
    [InlineData("minimumAge", 0, "invalidSignUpSettings")]
    public async Task Complete_WithWrongSignUpSettings_IsRefused(string field, object value, string error)
    {
        await PrepareAndConfirmAuthenticatorAsync();
        JsonObject request = Request();
        request["signUp"]![field] = JsonValue.Create(value);

        Assert.Equal(error, await SendAndFailAsync("complete", request));
    }

    [Fact]
    public async Task LegalPage_ShowsWhatWasEnteredInTheSetup_AlsoAfterARestart()
    {
        const string Rules = "Be &lt;b&gt;kind&lt;/b&gt;.";
        Assert.DoesNotContain(Rules, await _browser.GetStringAsync("/legal", TestEnd), StringComparison.Ordinal);

        await PrepareAndConfirmAuthenticatorAsync();
        await SendAsync("complete", Request());
        Assert.Contains(Rules, await _browser.GetStringAsync("/legal", TestEnd), StringComparison.Ordinal);

        await RestartAsync();
        Assert.Contains(Rules, await _browser.GetStringAsync("/legal", TestEnd), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_ThatIsNotJson_IsRefused()
    {
        using var asForm = new StringContent(Request().ToJsonString(), Encoding.UTF8, "text/plain");
        using var broken = new StringContent("{", Encoding.UTF8, "application/json");

        using HttpResponseMessage first = await _browser.PostAsync("/setup/api/check-code", asForm, TestEnd);
        using HttpResponseMessage second = await _browser.PostAsync("/setup/api/check-code", broken, TestEnd);

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    private JsonObject Request()
    {
        return new JsonObject
        {
            ["setupCode"] = _setupCode,
            ["nodeName"] = "Robin's Node",
            ["serverName"] = "Tavern",
            ["username"] = "Robin",
            ["password"] = "correct horse battery",
            ["recoveryPassword"] = RecoveryPassword,
            ["authenticatorCode"] = "000000",
            ["legal"] = new JsonObject
            {
                ["operatorName"] = "Example Group",
                ["postalAddress"] = "",
                ["email"] = "",
                ["morePrivacy"] = "",
                ["rules"] = "Be <b>kind</b>.",
            },
            ["signUp"] = new JsonObject
            {
                ["mode"] = "inviteOnly",
                ["needsApproval"] = false,
                ["minimumAge"] = 16,
            },
        };
    }

    private async Task PrepareAndConfirmAuthenticatorAsync()
    {
        (_, JsonNode? prepared) = await SendAsync("authenticator", Request());
        Assert.Contains("<svg", (string)prepared!["qrCode"]!, StringComparison.Ordinal);

        JsonObject request = Request();
        request["authenticatorCode"] = new Totp(Base32Encoding.ToBytes((string)prepared["secret"]!)).ComputeTotp();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("confirm-authenticator", request)).Status);
    }

    private async Task AssertClosedAsync()
    {
        Assert.Equal("alreadyDone", await SendAndFailAsync("state", null));
        Assert.Equal("alreadyDone", await SendAndFailAsync("complete", Request()));
        Assert.False(File.Exists(SetupCodeFile));

        using HttpResponseMessage page = await _browser.GetAsync("/setup/", TestEnd);
        using HttpResponseMessage start = await _browser.GetAsync("/", TestEnd);
        Assert.Equal("/", page.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
    }

    private async Task RestartAsync()
    {
        _node!.Kill();
        await _node.WaitForExitAsync(TestEnd);
        _node.Dispose();
        _node = NodeProgram.Start(_temporary.Path);
        await _node.WaitForLogAsync("INFO NodeStarted", TestEnd, times: 2);
    }

    private async Task<string> SendAndFailAsync(string step, JsonObject? request)
    {
        (HttpStatusCode status, JsonNode? answer) = await SendAsync(step, request);
        Assert.InRange((int)status, 400, 499);
        return (string)answer!["error"]!;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Answer)> SendAsync(string step, JsonObject? request)
    {
        string path = $"/setup/api/{step}";
        using HttpResponseMessage response = request is null
            ? await _browser.GetAsync(path, TestEnd)
            : await _browser.PostAsJsonAsync(path, request, TestEnd);

        string text = await response.Content.ReadAsStringAsync(TestEnd);
        return (response.StatusCode, text.Length == 0 ? null : JsonNode.Parse(text));
    }
}
