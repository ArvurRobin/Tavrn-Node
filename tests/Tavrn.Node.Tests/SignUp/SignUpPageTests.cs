using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace Tavrn.Node.Tests.SignUp;

/// <summary>Signs up on the finished program, the way the sign-up page does.</summary>
public sealed class SignUpPageTests : IAsyncLifetime
{
    private readonly RunningNode _node = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _node.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SignUp_AfterASetupWithOpenSignUp_CreatesAnAccount()
    {
        await _node.SetUpAsync(TestEnd);
        Assert.Contains("Create an account", await _node.Browser.GetStringAsync("/sign-up/", TestEnd));

        JsonNode state =
            await _node.SendAsync("/sign-up/api/start", new JsonObject { ["inviteCode"] = "" }, TestEnd);
        Assert.Equal("Robin's Node", (string)state["nodeName"]!);
        Assert.True((bool)state["needsApproval"]!);

        string[] backupCodes = await _node.SignUpAsync("anna", TestEnd);

        Assert.Equal(10, backupCodes.Length);
        string log = _node.ReadLog();
        Assert.DoesNotContain("anna", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("127.0.0.1", log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("authenticator")]
    [InlineData("complete")]
    public async Task EveryStep_ThroughAProxyWithoutHttps_IsRefused(string step)
    {
        _node.Browser.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");

        using HttpResponseMessage response =
            await _node.Browser.PostAsJsonAsync($"/sign-up/api/{step}", new JsonObject(), TestEnd);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("httpsNeeded", await response.Content.ReadAsStringAsync(TestEnd), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignUp_BeforeTheSetup_IsRefused()
    {
        var request = new JsonObject { ["inviteCode"] = "" };

        using HttpResponseMessage response =
            await _node.Browser.PostAsJsonAsync("/sign-up/api/start", request, TestEnd);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
