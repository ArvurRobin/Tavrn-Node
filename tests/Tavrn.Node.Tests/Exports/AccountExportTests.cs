using System.Text;
using System.Text.Json.Nodes;
using Tavrn.Node.Accounts;
using Tavrn.Node.Exports;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Chat;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Exports;

public sealed class AccountExportTests : IAsyncLifetime
{
    private readonly TestChat _test = new();
    private AccountExport _export = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Servers.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _export = new AccountExport(Accounts.Database, Accounts.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Export_ContainsEverythingOfTheAccountInReadableForm()
    {
        ulong first = await _test.SendAsync(_test.Anna, "Grüße 👋");
        ulong others = await _test.SendAsync(_test.Ben, "Ben's words");
        await _test.ReactAsync(_test.Anna, others, "👍");
        await _test.SendAsync(_test.Anna, "Pizza?", poll: new NewPoll { Options = { "Yes", "No" } });
        var report = new ReportRequest { MessageId = others, Reason = "Too short" };
        await _test.Servers.SucceedAsync(_test.Anna, new Request { Report = report });

        (string text, JsonNode export) = await ExportAsync(_test.Anna);

        Assert.Equal("Anna", (string)export["account"]![0]!["username"]!);
        Assert.Equal("Tavern", (string)export["servers"]![0]!["name"]!);
        Assert.Equal("User", (string)export["servers"]![0]!["role"]!);
        JsonArray messages = export["messages"]!.AsArray();
        Assert.Equal(["Grüße 👋", "Pizza?"], messages.Select(message => (string)message!["text"]!));
        Assert.Equal(first, (ulong)messages[0]!["messageId"]!);
        Assert.Equal("general", (string)messages[0]!["channel"]!);
        Assert.Equal("Yes\nNo", (string)messages[1]!["pollOptions"]!);
        Assert.Equal("👍", (string)export["reactions"]![0]!["emojis"]!);
        Assert.Equal("Too short", (string)export["openReports"]![0]!["reason"]!);

        // The data of someone else, and secrets that only the Node needs.
        Assert.DoesNotContain("Ben", text, StringComparison.Ordinal);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LargeExport_ContainsEveryMessageOnce()
    {
        await Accounts.RunAsync(
            $"""
            WITH RECURSIVE numbers (n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < 1000)
            INSERT INTO messages (server_number, channel_id, thread_id, author_id, sent_at, text)
            SELECT server_number, channel_id, 0, {_test.Anna.Value}, n, 'Text ' || n
            FROM numbers, channels WHERE channel_id = {_test.Channel}
            """,
            TestEnd);

        (_, JsonNode export) = await ExportAsync(_test.Anna);

        IEnumerable<string> texts = export["messages"]!.AsArray().Select(message => (string)message!["text"]!);
        Assert.Equal(Enumerable.Range(1, 1000).Select(number => $"Text {number}"), texts);
    }

    [Fact]
    public async Task Export_RunsOncePerAccountAndTwiceInTotal()
    {
        var end = new TaskCompletionSource();
        Task<bool> first = _export.TryRunAsync(_test.Anna, () => end.Task);

        Assert.False(await RunShortAsync(_test.Anna));
        Assert.True(await RunShortAsync(_test.Ben));
        Task<bool> second = _export.TryRunAsync(_test.Ben, () => end.Task);
        Assert.False(await RunShortAsync(_test.Owner));

        end.SetResult();
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(await RunShortAsync(_test.Anna));
    }

    private Task<bool> RunShortAsync(AccountId account)
    {
        return _export.TryRunAsync(account, () => Task.CompletedTask);
    }

    private async Task<(string Text, JsonNode Export)> ExportAsync(AccountId account)
    {
        using var file = new MemoryStream();
        await _export.WriteAsync(file, account, TestEnd);
        string text = Encoding.UTF8.GetString(file.ToArray());
        return (text, JsonNode.Parse(text)!);
    }
}
