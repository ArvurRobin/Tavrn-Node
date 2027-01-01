using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Updates;

/// <summary>
/// Updates the native program the way a Node Admin does. It needs signed versions, so only scripts/test-update.sh runs
/// it.
/// </summary>
public sealed class RealUpdateTests : IDisposable
{
    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(1);
    private static readonly string? s_releases = Environment.GetEnvironmentVariable("TAVRN_TEST_RELEASES");

    private readonly RunningNode _node = new();
    private readonly TemporaryFolder _published = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _node.Dispose();
        _published.Dispose();
    }

    [Fact]
    public async Task NodeAdmin_InstallsAVersionThatWorksAndThenOneThatDoesNot()
    {
        if (s_releases is null)
        {
            Assert.Skip("Only scripts/test-update.sh provides the versions for this test.");
        }

        await using var server = new TestReleaseServer(_published.Path);
        await server.StartAsync();
        await _node.StartAsync(TestEnd, server.Address);
        string[] codes = await _node.SetUpAsync(TestEnd);
        string key = await LogInAsync(codes[0]);

        await InstallAsync("9.0.0", key, codes[1]);
        JsonNode updated = await WaitForAsync(key, state => (string)state["version"]! == "9.0.0");
        Assert.Null((string?)updated["failedVersion"]);

        await InstallAsync("9.1.0", key, codes[2]);
        JsonNode undone = await WaitForAsync(key, state => (string?)state["failedVersion"] == "9.1.0");
        Assert.Equal("9.0.0", (string)undone["version"]!);

        // Of each day, only the newest one stays.
        Assert.Single(Directory.GetFiles(Path.Combine(_node.FolderPath, "backups"), "*.tavrn-backup"));
    }

    private async Task<string> LogInAsync(string backupCode)
    {
        var login = new JsonObject
        {
            ["username"] = "Robin",
            ["password"] = RunningNode.Password,
            ["code"] = backupCode,
            ["deviceName"] = "Test",
            ["isBrowser"] = false,
        };
        return (string)(await _node.SendAsync("/api/login", login, TestEnd))["sessionKey"]!;
    }

    private async Task InstallAsync(string version, string key, string code)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(s_releases!, version)))
        {
            File.Copy(file, _published.File(Path.GetFileName(file)), overwrite: true);
        }

        JsonNode found = (await SendAsync(HttpMethod.Post, "/api/admin/updates/check", key, []))!;
        Assert.True((string?)found["status"]!["newVersion"] == version, found.ToJsonString());
        var install = new JsonObject { ["version"] = version, ["code"] = code };
        await SendAsync(HttpMethod.Post, "/api/admin/updates/install", key, install);
    }

    private async Task<JsonNode> WaitForAsync(string key, Func<JsonNode, bool> isDone)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
        limit.CancelAfter(s_patience);
        while (true)
        {
            try
            {
                JsonNode? state = await SendAsync(HttpMethod.Get, "/api/admin/updates", key, null);
                if (state is not null && isDone(state))
                {
                    return state;
                }
            }
            catch (HttpRequestException)
            {
                // The Node is being restarted.
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
        }
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, string key, JsonObject? content)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = content is null ? null : JsonContent.Create(content);
        using HttpResponseMessage response = await _node.Browser.SendAsync(request, TestEnd);
        response.EnsureSuccessStatusCode();
        string text = await response.Content.ReadAsStringAsync(TestEnd);
        return text.Length == 0 ? null : JsonNode.Parse(text);
    }
}
