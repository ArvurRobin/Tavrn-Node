using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>The limits, which keep one person or one busy Server from slowing down all others.</summary>
public sealed class MessageLimitTests : IAsyncLifetime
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

    [Fact]
    public async Task Person_CanSendFiveAtOnceAndThenOnePerSecond()
    {
        for (int i = 0; i < 5; i++)
        {
            await _test.Servers.SucceedAsync(_test.Anna, _test.Write("x"));
        }

        Reply refused = await _test.Servers.AskAsync(_test.Anna, _test.Write("x"));
        Assert.Equal(ErrorCode.TryAgain, refused.Error);
        Assert.Equal(1u, refused.WaitSeconds);

        // Others are not concerned.
        await _test.Servers.SucceedAsync(_test.Ben, _test.Write("x"));

        _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(1);
        await _test.Servers.SucceedAsync(_test.Anna, _test.Write("x"));
        Assert.Equal(ErrorCode.TryAgain, await _test.Servers.FailAsync(_test.Anna, _test.Write("x")));
    }

    [Fact]
    public async Task Person_HasOneLimitForAllServers()
    {
        Google.Protobuf.ByteString inn = await _test.Servers.CreateServerAsync(_test.Anna, "Inn");
        var load = new Request { ServerId = inn, LoadServer = new LoadServerRequest() };
        LoadedServer server = (await _test.Servers.SucceedAsync(_test.Anna, load)).LoadedServer;
        for (int i = 0; i < 5; i++)
        {
            await _test.Servers.SucceedAsync(_test.Anna, _test.Write("x"));
        }

        Request elsewhere = _test.Write("x", server.Access.Channels.Single(one => one.Name == "general").ChannelId);
        elsewhere.ServerId = inn;
        Assert.Equal(ErrorCode.TryAgain, await _test.Servers.FailAsync(_test.Anna, elsewhere));
    }

    [Fact]
    public async Task Server_HasALimitOfItsOwn()
    {
        await _test.ChangeSettingAsync(ServerSetting.MessagesAtOnce, 2);
        await _test.ChangeSettingAsync(ServerSetting.MessagesPerSecond, 1);

        await _test.Servers.SucceedAsync(_test.Anna, _test.Write("x"));
        await _test.Servers.SucceedAsync(_test.Ben, _test.Write("x"));

        Assert.Equal(ErrorCode.TryAgain, await _test.Servers.FailAsync(_test.Owner, _test.Write("x")));
        _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(1);
        await _test.Servers.SucceedAsync(_test.Owner, _test.Write("x"));
    }

    [Fact]
    public async Task RefusedMessage_CanBeSentAgainWithTheSameActionId()
    {
        for (int i = 0; i < 5; i++)
        {
            await _test.Servers.SucceedAsync(_test.Anna, _test.Write("x"));
        }

        Request late = _test.Write("late");
        await _test.Servers.FailAsync(_test.Anna, late);
        _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(1);

        // The app repeats the request as it is. A connection that breaks afterwards must not send it twice. The repeat
        // counts as well, because the Node has to look it up.
        Reply first = await _test.Servers.SucceedAsync(_test.Anna, late);
        _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(1);
        Reply second = await _test.Servers.SucceedAsync(_test.Anna, late);

        Assert.Equal(first.CreatedId, second.CreatedId);
        Assert.Equal(6L, await _test.CountAsync("messages"));
    }

    [Fact]
    public async Task Posts_CountLikeMessages()
    {
        (ulong forum, _) = await _test.Servers.CreateForumAsync("questions", []);
        var post = new CreatePostRequest { ChannelId = forum, Title = "x", Text = "x" };
        for (int i = 0; i < 5; i++)
        {
            await _test.Servers.SucceedAsync(_test.Anna, new Request { CreatePost = post });
        }

        Assert.Equal(
            ErrorCode.TryAgain,
            await _test.Servers.FailAsync(_test.Anna, new Request { CreatePost = post }));
    }
}
