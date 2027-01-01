using System.Net;
using System.Text.Json.Nodes;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Reset;

/// <summary>Runs the command the way a person at the machine does, also next to a running Node.</summary>
public sealed class NodeAdminResetTests : IAsyncLifetime
{
    private const string NewPassword = "a completely new password";

    private readonly TestAccounts _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Reset_WhileTheNodeRuns_LeadsToANewLoginAndEndsTheOldOne()
    {
        using var node = new RunningNode();
        await node.StartAsync(TestEnd);
        string[] oldCodes = await node.SetUpAsync(TestEnd);
        string sessionKey = (await LogInAsync(node, RunningNode.Password, oldCodes[0]))!;
        Assert.Equal(HttpStatusCode.OK, await OpenAccountAsync(node, sessionKey));

        (int exitCode, string output, _) = await RunAsync(node.FolderPath);

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await OpenAccountAsync(node, sessionKey));
        string code = ReadCode(output, node.Address.Port);
        string[] newCodes = await node.ChooseNewLoginAsync(code, NewPassword, TestEnd);
        Assert.Null(await LogInAsync(node, RunningNode.Password, oldCodes[1]));
        string newKey = (await LogInAsync(node, NewPassword, newCodes[0]))!;
        Assert.Equal(HttpStatusCode.OK, await OpenAccountAsync(node, newKey));
        Assert.DoesNotContain(code, node.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_WithSeveralNodeAdmins_NeedsANameAndResetsOnlyThatOne()
    {
        await _test.CreateNodeAdminAsync("Robin", TestEnd);
        await _test.SignUpAsync("anna", TestEnd);
        await _test.SignUpAsync("bert", TestEnd);
        await _test.RunAsync("UPDATE accounts SET is_node_admin = 1 WHERE username = 'anna'", TestEnd);

        (int withoutName, _, string choices) = await RunAsync(_test.FolderPath);
        (int notNodeAdmin, _, string otherChoices) = await RunAsync(_test.FolderPath, "bert");

        Assert.Equal(ExitCode.NeedsAttention, withoutName);
        Assert.EndsWith("anna, Robin", choices.TrimEnd(), StringComparison.Ordinal);
        Assert.Equal(ExitCode.NeedsAttention, notNodeAdmin);
        Assert.EndsWith("anna, Robin", otherChoices.TrimEnd(), StringComparison.Ordinal);
        Assert.Equal(3L, await CountLoginsAsync());

        (int exitCode, _, _) = await RunAsync(_test.FolderPath, "ROBIN");

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Equal(
            "Robin",
            await _test.ReadAsync(
                "SELECT username FROM action_log JOIN accounts ON accounts.account_id = actor_id WHERE action = 81",
                TestEnd));
        Assert.Equal(2L, await CountLoginsAsync());
        Assert.Equal(
            "Robin",
            await _test.ReadAsync("SELECT username FROM accounts JOIN login_resets USING (account_id)", TestEnd));
    }

    [Fact]
    public async Task Reset_WithASuspendedNodeAdmin_OffersOnlyTheOther()
    {
        await _test.CreateNodeAdminAsync("Robin", TestEnd);
        await _test.SignUpAsync("anna", TestEnd);
        await _test.RunAsync(
            "UPDATE accounts SET is_node_admin = 1, suspended_at = 1, suspension_reason = 'x' WHERE username = 'anna'",
            TestEnd);

        (int exitCode, string output, _) = await RunAsync(_test.FolderPath);

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Contains("login of Robin", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_BeforeTheSetup_IsRefused()
    {
        (int exitCode, _, string errors) = await RunAsync(_test.FolderPath);

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.Contains("no Node Admin yet", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_WithTheDatabaseOfAnotherVersion_ChangesNothing()
    {
        await _test.CreateNodeAdminAsync("Robin", TestEnd);
        await _test.RunAsync("DELETE FROM schema_version WHERE number > 1", TestEnd);

        (int exitCode, _, string errors) = await RunAsync(_test.FolderPath);

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.Contains("another version", errors, StringComparison.Ordinal);
        Assert.Equal(1L, await CountLoginsAsync());
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM schema_version", TestEnd));
    }

    [Fact]
    public async Task Reset_InAWrongFolder_CreatesNoNode()
    {
        using var temporary = new TemporaryFolder();
        string missing = temporary.File("missing");

        (int inMissing, _, _) = await RunAsync(missing);
        (int inEmpty, _, _) = await RunAsync(temporary.Path);

        Assert.Equal(ExitCode.NeedsAttention, inMissing);
        Assert.False(Directory.Exists(missing));
        Assert.Equal(ExitCode.NeedsAttention, inEmpty);
        Assert.Empty(Directory.GetFiles(temporary.Path));
    }

    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(
        string dataFolder,
        params string[] username)
    {
        string[] arguments = ["reset-node-admin", .. username, "--data-folder", dataFolder];
        using NodeProgram command = NodeProgram.StartWithArguments(dataFolder, arguments);
        return await command.FinishAsync(TestEnd);
    }

    private static string ReadCode(string output, int port)
    {
        string start = $"http://localhost:{port}/reset/#code=";
        string link = Assert.Single(output.Split('\n'), line => line.StartsWith(start, StringComparison.Ordinal));
        return link[start.Length..].Trim();
    }

    /// <summary>Returns the key of the new session, or nothing if the login was refused.</summary>
    private static async Task<string?> LogInAsync(RunningNode node, string password, string code)
    {
        var request = new JsonObject
        {
            ["username"] = "Robin",
            ["password"] = password,
            ["code"] = code,
            ["deviceName"] = "Test",
            ["isBrowser"] = false,
        };
        using HttpResponseMessage response = await node.Browser.PostAsJsonAsync("/api/login", request, TestEnd);
        string answer = await response.Content.ReadAsStringAsync(TestEnd);
        return response.IsSuccessStatusCode ? (string?)JsonNode.Parse(answer)!["sessionKey"] : null;
    }

    private static async Task<HttpStatusCode> OpenAccountAsync(RunningNode node, string sessionKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account");
        request.Headers.Add("Authorization", "Bearer " + sessionKey);
        using HttpResponseMessage response = await node.Browser.SendAsync(request, TestEnd);
        return response.StatusCode;
    }

    private async Task<object> CountLoginsAsync()
    {
        return await _test.ReadAsync("SELECT COUNT(password_hash) FROM accounts", TestEnd);
    }
}
