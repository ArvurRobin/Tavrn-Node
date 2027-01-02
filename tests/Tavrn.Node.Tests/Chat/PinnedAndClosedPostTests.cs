using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol.Messages;
using Xunit;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Tests.Chat;

/// <summary>Posts that stay at the top of their forum, and posts that take no more answers.</summary>
public sealed class PinnedAndClosedPostTests : IAsyncLifetime
{
    private readonly TestForum _test = new();

    private TestServers Servers => _test.Servers;

    private AccountId Anna => _test.Chat.Anna;

    private AccountId Ben => _test.Chat.Ben;

    private AccountId Owner => _test.Chat.Owner;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData(PostOrder.LastMessage)]
    [InlineData(PostOrder.Newest)]
    public async Task PinnedPosts_ComeFirstInBothOrders(PostOrder order)
    {
        ulong rules = await _test.PostAsync(Owner, "rules", _test.Linux);
        ulong help = await _test.PostAsync(Owner, "help");
        await _test.PostAsync(Anna, "sound", _test.Linux);
        await _test.PostAsync(Anna, "video");
        await _test.PinAsync(Owner, rules);
        await _test.PinAsync(Owner, help);

        Assert.Equal(["help", "rules", "video", "sound"], await _test.ListTitlesAsync(order));
        Assert.Equal(["rules", "sound"], await _test.ListTitlesAsync(order, _test.Linux));
        Assert.True((await _test.FindAsync(rules)).IsPinned);

        await _test.PinAsync(Owner, help, isPinned: false);
        Assert.Equal(["rules", "video", "sound", "help"], await _test.ListTitlesAsync(order));
    }

    [Theory]
    [InlineData(PostOrder.LastMessage, 3)]
    [InlineData(PostOrder.LastMessage, 27)]
    [InlineData(PostOrder.Newest, 25)]
    public async Task Pages_ContinueAfterPinnedPosts(PostOrder order, int pinned)
    {
        for (int number = 0; number < 32; number++)
        {
            ulong post = await _test.PostAsync(Anna, $"{number}");
            if (number < pinned)
            {
                await _test.PinAsync(Owner, post);
            }
        }

        PostList first = await _test.ListAsync(Ben, order);
        Thread last = first.Posts[^1].Thread;
        var next = new ListPostsRequest
        {
            ChannelId = _test.Id,
            Order = order,
            BeforeMessageId = order == PostOrder.Newest ? last.MessageId : last.LastMessageId,
            BeforeIsPinned = last.IsPinned,
        };
        PostList second = (await Servers.SucceedAsync(Ben, new Request { ListPosts = next })).PostList;

        Assert.Equal((25, true, 7, false), (first.Posts.Count, first.HasMore, second.Posts.Count, second.HasMore));
        Thread[] all = [.. first.Posts.Concat(second.Posts).Select(post => post.Thread)];
        Assert.Equal(32, all.DistinctBy(thread => thread.ThreadId).Count());
        Assert.All(all[..pinned], thread => Assert.True(thread.IsPinned));
    }

    [Fact]
    public async Task Pinning_NeedsItsPermissionAndHasTheLimitOfTheServer()
    {
        ulong first = await _test.PostAsync(Anna, "first");
        ulong second = await _test.PostAsync(Anna, "second");
        await _test.Chat.ChangeSettingAsync(ServerSetting.Pins, 1);

        Assert.Equal(ErrorCode.NotAllowed, (await _test.PinAsync(Anna, first)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.PinAsync(Owner, first)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.PinAsync(Owner, first)).Error);
        Assert.Equal(ErrorCode.TooMany, (await _test.PinAsync(Owner, second)).Error);
    }

    [Fact]
    public async Task ClosedPost_TakesNoMoreAnswers()
    {
        ulong post = await _test.PostAsync(Anna, "Sound");
        ulong answer = await _test.AnswerAsync(Ben, post, "Is it mutde?");

        Assert.Equal(ErrorCode.NotAllowed, (await _test.CloseAsync(Ben, post)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.CloseAsync(Anna, post)).Error);
        Assert.Equal(ClosedBy.Author, (await _test.FindAsync(post)).ClosedBy);

        Request late = _test.Chat.Write("Late", _test.Id, post);
        Assert.Equal(ErrorCode.PostClosed, await Servers.FailAsync(Ben, late.Clone()));
        Assert.Equal(ErrorCode.PostClosed, await Servers.FailAsync(Owner, late.Clone()));

        // What is there still belongs to its authors.
        Assert.Equal(ErrorCode.Unspecified, (await _test.Chat.EditAsync(Ben, answer, "Is it muted?")).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.Chat.DeleteAsync(Ben, answer)).Error);

        Assert.Equal(ErrorCode.Unspecified, (await _test.CloseAsync(Anna, post, isClosed: false)).Error);
        await _test.AnswerAsync(Ben, post, "In time");
        Assert.DoesNotContain(await Servers.ReadLogAsync(), entry => entry.Action == LoggedAction.PostClosed);
    }

    [Fact]
    public async Task PostClosedByAModerator_CannotBeOpenedByItsAuthor()
    {
        AccountId moderator = await _test.Chat.AddModeratorAsync("Mod");
        ulong post = await _test.PostAsync(Anna, "Quarrel");
        await _test.CloseAsync(Anna, post);

        Assert.Equal(ErrorCode.Unspecified, (await _test.CloseAsync(moderator, post)).Error);
        Assert.Equal(ClosedBy.Moderator, (await _test.FindAsync(post)).ClosedBy);
        Assert.Equal(ErrorCode.NotAllowed, (await _test.CloseAsync(Anna, post, isClosed: false)).Error);

        // Closing it once more must not turn it into a post that Anna has closed.
        Assert.Equal(ErrorCode.NotAllowed, (await _test.CloseAsync(Anna, post)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.CloseAsync(moderator, post, isClosed: false)).Error);

        IList<LogEntry> log = await Servers.ReadLogAsync();
        Assert.Equal(
            [(LoggedAction.PostOpenedAgain, "Quarrel"), (LoggedAction.PostClosed, "Quarrel")],
            log.Take(2).Select(entry => (entry.Action, entry.Subject)));
    }
}
