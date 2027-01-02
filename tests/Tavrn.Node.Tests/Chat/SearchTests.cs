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

    [Fact]
    public async Task Search_FindsPostsByTitleAndByContent()
    {
        ulong message = await _test.SendAsync(_test.Anna, "A topic");
        ulong byTitle = await _test.CreatePostFromAsync(_test.Anna, message, "Grüne Äpfel");
        ulong inAnswer = await _test.SendAsync(_test.Ben, "apfel cake", _test.Forum, byTitle);

        MessagePage page = await _test.SearchPageAsync(_test.Ben, "apfel");

        // The title stands for the first message, and every result says to which post it belongs.
        Protocol.Messages.Thread post = Assert.Single(page.Threads);
        Assert.Equal((byTitle, "Grüne Äpfel"), (post.ThreadId, post.Name));
        Message cake = Assert.Single((await _test.SearchPageAsync(_test.Ben, "cake")).Messages);
        Assert.Equal(inAnswer, cake.MessageId);
        Message titled = Assert.Single((await _test.SearchPageAsync(_test.Ben, "grune apf")).Messages);
        Assert.Equal(post.MessageId, titled.MessageId);
        Assert.Equal(2, page.Messages.Count);
        Assert.Empty((await _test.SearchPageAsync(_test.Ben, "apfel", _test.Channel)).Messages);
        Assert.Single((await _test.SearchPageAsync(_test.Ben, "apfel", author: (ulong)_test.Anna.Value)).Messages);
    }

    [Fact]
    public async Task Search_ForATitle_FollowsItsChanges()
    {
        ulong message = await _test.SendAsync(_test.Anna, "A topic");
        ulong thread = await _test.CreatePostFromAsync(_test.Anna, message, "pear");
        await _test.SendAsync(_test.Ben, "An answer", _test.Forum, thread);
        ulong first = (await _test.LoadAsync(_test.Ben, _test.Forum, thread)).Messages[0].MessageId;

        var rename = new RenameThreadRequest { ThreadId = thread, Name = "plum" };
        await _test.Servers.SucceedAsync(_test.Anna, new Request { RenameThread = rename });
        Assert.Empty((await _test.SearchPageAsync(_test.Ben, "pear")).Messages);
        Assert.Single((await _test.SearchPageAsync(_test.Ben, "plum")).Messages);

        // The post stays when its first message is deleted, so it can still be found.
        await _test.DeleteAsync(_test.Anna, first);
        MessagePage page = await _test.SearchPageAsync(_test.Ben, "plum");
        Assert.True(Assert.Single(page.Messages).IsDeleted);
        Assert.Equal("plum", Assert.Single(page.Threads).Name);

        var delete = new DeleteThreadRequest { ThreadId = thread, Reason = "x" };
        await _test.Servers.SucceedAsync(_test.Owner, new Request { DeleteThread = delete });
        Assert.Empty((await _test.SearchPageAsync(_test.Ben, "plum")).Messages);
    }

    [Fact]
    public async Task Search_ForATitle_KeepsHiddenForumsHidden()
    {
        ulong message = await _test.SendAsync(_test.Anna, "A topic");
        await _test.CreatePostFromAsync(_test.Anna, message, "pear");
        var rule = new ChannelRule
        {
            AccountId = (ulong)_test.Ben.Value,
            Levels = { Servers.TestServers.Level(Permission.Messages, level: 0) },
        };
        await _test.Servers.SetRuleAsync(_test.Forum, rule);

        Assert.Empty((await _test.SearchPageAsync(_test.Ben, "pear")).Messages);
        Assert.Single((await _test.SearchPageAsync(_test.Owner, "pear")).Messages);
    }

    [Fact]
    public async Task Search_MixesTitlesAndMessagesInItsPages()
    {
        (ulong forum, _) = await _test.Servers.CreateForumAsync("questions", []);
        for (int i = 0; i < 20; i++)
        {
            await _test.SendAsync(_test.Anna, $"plum {i}");

            // Its title and its text both contain the word, but it is only one result.
            var post = new CreatePostRequest { ChannelId = forum, Title = $"Plum {i}", Text = "About a plum" };
            await _test.Servers.SucceedAsync(_test.Anna, new Request { CreatePost = post });
            _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        }

        MessagePage first = await _test.SearchPageAsync(_test.Ben, "plum");
        MessagePage second = await _test.SearchPageAsync(_test.Ben, "plum", before: first.Messages[^1].MessageId);

        Assert.Equal((25, true), (first.Messages.Count, first.HasMore));
        Assert.Equal((15, false), (second.Messages.Count, second.HasMore));
        ulong[] found = [.. first.Messages.Concat(second.Messages).Select(message => message.MessageId)];
        Assert.Equal(found.Distinct().OrderDescending(), found);
    }
}
