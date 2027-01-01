using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>The search within one Server.</summary>
public sealed class SearchTests : IAsyncLifetime
{
    private readonly TestChat _test = new();

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData("cafe")]
    [InlineData("CAFÉ")]
    [InlineData("münch")]
    [InlineData("munchen caf")]
    [InlineData("привет")]
    public async Task Search_FindsBeginningsOfWordsWithoutCaseAndAccents(string words)
    {
        await _test.SendAsync(_test.Anna, "Ein Café in München, привет!");
        await _test.SendAsync(_test.Anna, "Something else");

        Assert.Equal(["Ein Café in München, привет!"], await _test.SearchAsync(_test.Ben, words));
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("a\" OR \"b")]
    [InlineData("text : x")]
    [InlineData("x* NOT y")]
    [InlineData("(x")]
    [InlineData("s1")]
    public async Task Search_TakesEverythingLiterally(string words)
    {
        await _test.SendAsync(_test.Anna, "b");

        var search = new Request { SearchMessages = new SearchMessagesRequest { Words = words } };
        Reply reply = await _test.Servers.AskAsync(_test.Ben, search);

        Assert.True(reply.Error == ErrorCode.InvalidText || reply.MessagePage.Messages.Count == 0);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ?! ")]
    public async Task Search_WithoutAWord_IsRefused(string words)
    {
        var search = new Request { SearchMessages = new SearchMessagesRequest { Words = words } };

        Assert.Equal(ErrorCode.InvalidText, await _test.Servers.FailAsync(_test.Ben, search));
    }

    [Fact]
    public async Task Search_CanBeNarrowedToAChannelAndAnAuthor()
    {
        ulong news = await _test.Servers.CreateChannelAsync("news");
        await _test.SendAsync(_test.Anna, "apple one");
        await _test.SendAsync(_test.Anna, "apple two", news);
        await _test.SendAsync(_test.Ben, "apple three", news);

        Assert.Equal(["apple three", "apple two", "apple one"], await _test.SearchAsync(_test.Ben, "apple"));
        Assert.Equal(["apple three", "apple two"], await _test.SearchAsync(_test.Ben, "apple", news));
        Assert.Equal(
            ["apple two"],
            await _test.SearchAsync(_test.Ben, "apple", news, author: (ulong)_test.Anna.Value));
    }

    [Fact]
    public async Task Search_NeverFindsMessagesOfAnotherServer()
    {
        await _test.SendAsync(_test.Anna, "pear");
        AccountId stranger = await _test.Servers.Accounts.SignUpAsync(
            "Stranger",
            TestContext.Current.CancellationToken);
        Google.Protobuf.ByteString inn = await _test.Servers.CreateServerAsync(stranger, "Inn");

        var search = new Request
        {
            ServerId = inn,
            SearchMessages = new SearchMessagesRequest { Words = "pear" },
        };
        Assert.Empty((await _test.Servers.SucceedAsync(stranger, search)).MessagePage.Messages);
    }

    [Fact]
    public async Task Search_ReturnsPages()
    {
        for (int i = 0; i < 30; i++)
        {
            await _test.SendAsync(_test.Anna, $"plum {i}");
        }

        var search = new SearchMessagesRequest { Words = "plum" };
        Reply first = await _test.Servers.SucceedAsync(_test.Ben, new Request { SearchMessages = search });
        search.BeforeMessageId = first.MessagePage.Messages[^1].MessageId;
        Reply second = await _test.Servers.SucceedAsync(_test.Ben, new Request { SearchMessages = search });

        Assert.Equal((25, true), (first.MessagePage.Messages.Count, first.MessagePage.HasMore));
        Assert.Equal((5, false), (second.MessagePage.Messages.Count, second.MessagePage.HasMore));
    }
}
