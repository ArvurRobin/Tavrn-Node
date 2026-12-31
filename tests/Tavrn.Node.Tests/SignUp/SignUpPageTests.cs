using System.Net;
using System.Text.Json.Nodes;
using OtpNet;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.SignUp;

/// <summary>Signs up on the finished program, the way the sign-up page does.</summary>
public sealed class SignUpPageTests : IAsyncLifetime
{
    private readonly TemporaryFolder _temporary = new();

    // Without this, a proxy set on the machine would be asked for the local address.
    private readonly HttpClient _browser = new(new SocketsHttpHandler { UseProxy = false });
    private NodeProgram? _node;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        int port = TestSettings.WriteWithFreePort(_temporary);
        _browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        _node = NodeProgram.Start(_temporary.Path);
        await _node.WaitForLogAsync("NodeStarted", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _node!.Dispose();
        _browser.Dispose();
        _temporary.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SignUp_AfterASetupWithOpenSignUp_CreatesAnAccount()
    {
        await SetUpAsync();
        Assert.Contains("Create an account", await _browser.GetStringAsync("/sign-up/", TestEnd));

        JsonNode state = await SendAsync("/sign-up/api/start", new JsonObject { ["inviteCode"] = "" });
        Assert.Equal("Robin's Node", (string)state["nodeName"]!);
        Assert.True((bool)state["needsApproval"]!);

        var request = new JsonObject { ["inviteCode"] = "", ["username"] = "anna" };
        JsonNode prepared = await SendAsync("/sign-up/api/authenticator", request);
        request["password"] = "correct horse battery";
        request["confirmsAge"] = true;
        request["acceptsRules"] = true;
        request["ticket"] = (string)prepared["ticket"]!;
        request["authenticatorCode"] = ComputeCode(prepared["authenticator"]!);
        JsonNode completed = await SendAsync("/sign-up/api/complete", request);

        Assert.Equal(10, completed["backupCodes"]!.AsArray().Count);
        Assert.True((bool)completed["isWaiting"]!);
        string log = _node!.ReadLog();
        Assert.DoesNotContain("anna", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("127.0.0.1", log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("authenticator")]
    [InlineData("complete")]
    public async Task EveryStep_ThroughAProxyWithoutHttps_IsRefused(string step)
    {
        _browser.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");

        using HttpResponseMessage response =
            await _browser.PostAsJsonAsync($"/sign-up/api/{step}", new JsonObject(), TestEnd);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("httpsNeeded", await response.Content.ReadAsStringAsync(TestEnd), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignUp_BeforeTheSetup_IsRefused()
    {
        var request = new JsonObject { ["inviteCode"] = "" };

        using HttpResponseMessage response = await _browser.PostAsJsonAsync("/sign-up/api/start", request, TestEnd);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static string ComputeCode(JsonNode authenticator)
    {
        return new Totp(Base32Encoding.ToBytes((string)authenticator["secret"]!)).ComputeTotp();
    }

    private async Task SetUpAsync()
    {
        var request = new JsonObject
        {
            ["setupCode"] = await File.ReadAllTextAsync(_temporary.File("setup-code.txt"), TestEnd),
            ["nodeName"] = "Robin's Node",
            ["username"] = "Robin",
            ["password"] = "correct horse battery",
            ["recoveryPassword"] = "another long password",
            ["legal"] = new JsonObject
            {
                ["operatorName"] = "Example Group",
                ["postalAddress"] = "Street 1",
                ["email"] = "mail@example.org",
                ["morePrivacy"] = "",
                ["rules"] = "Be kind.",
            },
            ["signUp"] = new JsonObject { ["mode"] = "open", ["needsApproval"] = true, ["minimumAge"] = 16 },
        };

        JsonNode prepared = await SendAsync("/setup/api/authenticator", request);
        request["authenticatorCode"] = ComputeCode(prepared);
        await SendAsync("/setup/api/confirm-authenticator", request);
        await SendAsync("/setup/api/complete", request);
    }

    private async Task<JsonNode> SendAsync(string path, JsonObject request)
    {
        using HttpResponseMessage response = await _browser.PostAsJsonAsync(path, request, TestEnd);
        string text = await response.Content.ReadAsStringAsync(TestEnd);
        Assert.True(response.IsSuccessStatusCode, text);
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }
}
