using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

public sealed class ReadMarkerTests : IAsyncLifetime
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
    public async Task Unread_CountsOnlyWhatOthersHaveWrittenSinceTheMarker()
    {
        ulong first = await _test.SendAsync(_test.Anna, "One");
        ulong second = await _test.SendAsync(_test.Anna, $"Two <@{_test.Ben.Value}>");

        Unread unread = Assert.Single(await ListUnreadAsync(_test.Ben));
        Assert.Equal((_test.Channel, second, 1u), (unread.ChannelId, unread.NewestMessageId, unread.Mentions));

        await MarkReadAsync(_test.Ben, _test.Channel, first);
        unread = Assert.Single(await ListUnreadAsync(_test.Ben));
        Assert.Equal((first, 1u), (unread.ReadMessageId, unread.Mentions));

        await MarkReadAsync(_test.Ben, _test.Channel, second);
        Assert.Empty(await ListUnreadAsync(_test.Ben));

        // An older device that has not heard of it yet cannot bring everything back.
        await MarkReadAsync(_test.Ben, _test.Channel, first);
        Assert.Empty(await ListUnreadAsync(_test.Ben));
    }

    [Fact]
    public async Task OwnMessage_IsReadAtOnce()
    {
        await _test.SendAsync(_test.Anna, "One");

        Assert.Empty(await ListUnreadAsync(_test.Anna));
    }

    [Fact]
    public async Task NewMember_StartsWithEverythingRead()
    {
        await _test.SendAsync(_test.Anna, "Old");
        AccountId newcomer = await _test.Servers.AddMemberAsync("Carla");
        Assert.Empty(await ListUnreadAsync(newcomer));

        ulong message = await _test.SendAsync(_test.Anna, "New");
        Assert.Equal(message, Assert.Single(await ListUnreadAsync(newcomer)).NewestMessageId);
    }

    [Fact]
    public async Task HiddenChannel_IsNeverUnread()
    {
        ulong hidden = await _test.CreateHiddenChannelAsync("secret");
        ulong message = await _test.SendAsync(_test.Owner, "Nobody knows", channel: hidden);

        Assert.Empty(await ListUnreadAsync(_test.Ben));
        var mark = new MarkReadRequest { ChannelId = hidden, MessageId = message };
        Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(_test.Ben, new Request { MarkRead = mark }));
    }

    [Fact]
    public async Task Marker_WithoutAChannelCoversTheWholeServer()
    {
        ulong news = await _test.Servers.CreateChannelAsync("news");
        await _test.SendAsync(_test.Anna, "One");
        ulong last = await _test.SendAsync(_test.Anna, "Two", channel: news);
        Assert.Equal(2, (await ListUnreadAsync(_test.Ben)).Count);

        await MarkReadAsync(_test.Ben, channel: 0, last);

        Assert.Empty(await ListUnreadAsync(_test.Ben));
    }

    [Fact]
    public async Task MessageOfTheFuture_CannotBeMarked()
    {
        ulong message = await _test.SendAsync(_test.Anna, "One");

        var mark = new MarkReadRequest { ChannelId = _test.Channel, MessageId = message + 100 };
        Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(_test.Ben, new Request { MarkRead = mark }));
    }

    private async Task<IList<Unread>> ListUnreadAsync(AccountId account)
    {
        var load = new Request { LoadUnread = new LoadUnreadRequest() };
        return (await _test.Servers.SucceedAsync(account, load)).UnreadList.Places;
    }

    private async Task MarkReadAsync(AccountId account, ulong channel, ulong message)
    {
        var mark = new MarkReadRequest { ChannelId = channel, MessageId = message };
        await _test.Servers.SucceedAsync(account, new Request { MarkRead = mark });
    }
}
