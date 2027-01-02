using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>Each forum offers its own tags. Posts are marked with them, and the list can be filtered.</summary>
public sealed class ForumTagTests : IAsyncLifetime
{
    private readonly TestForum _test = new();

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

    [Fact]
    public async Task Filter_ShowsPostsThatHaveAllTheTags()
    {
        await _test.PostAsync(Anna, "none");
        await _test.PostAsync(Anna, "linux", _test.Linux);
        await _test.PostAsync(Anna, "both", _test.Linux, _test.Solved);

        Assert.Equal(["both", "linux", "none"], await _test.ListTitlesAsync());
        Assert.Equal(["both", "linux"], await _test.ListTitlesAsync(PostOrder.LastMessage, _test.Linux));
        Assert.Equal(
            ["both"],
            await _test.ListTitlesAsync(PostOrder.Newest, _test.Solved, _test.Linux, _test.Linux));
        Assert.Empty(await _test.ListTitlesAsync(PostOrder.Newest, _test.Windows));
    }

    [Fact]
    public async Task Tags_CanBeRenamedSortedAddedAndRemovedAtOnce()
    {
        ulong post = await _test.PostAsync(Anna, "Sound", _test.Solved, _test.Linux);

        Reply reply = await _test.OfferAsync(
            Owner,
            new ForumTag { Name = "macOS" },
            new ForumTag { TagId = _test.Linux, Name = "Ubuntu" });

        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        IList<ForumTag> offered = await _test.ListOfferedAsync();
        Assert.Equal(["macOS", "Ubuntu"], offered.Select(tag => tag.Name));
        Assert.Equal(_test.Linux, offered[1].TagId);
        Assert.Equal([_test.Linux], (await _test.FindAsync(post)).TagIds);
        LogEntry entry = (await _test.Servers.ReadLogAsync())[0];
        Assert.Equal((LoggedAction.ChannelChanged, "questions"), (entry.Action, entry.Subject));
    }

    [Fact]
    public async Task Names_CanBeSwapped()
    {
        Reply reply = await _test.OfferAsync(
            Owner,
            new ForumTag { TagId = _test.Solved, Name = "Linux" },
            new ForumTag { TagId = _test.Linux, Name = "Solved" });

        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        Assert.Equal(["Linux", "Solved"], (await _test.ListOfferedAsync()).Select(tag => tag.Name));
    }

    [Fact]
    public async Task Tags_ThatMakeNoSense_AreRefused()
    {
        ForumTag[] many = [.. Enumerable.Range(0, 21).Select(number => new ForumTag { Name = $"{number}" })];
        var known = new ForumTag { TagId = _test.Solved, Name = "a" };

        Assert.Equal(ErrorCode.TooMany, (await _test.OfferAsync(Owner, many)).Error);
        Assert.Equal(ErrorCode.InvalidText, (await _test.OfferAsync(Owner, new ForumTag { Name = " " })).Error);
        Assert.Equal(
            ErrorCode.InvalidText,
            (await _test.OfferAsync(Owner, new ForumTag { Name = new string('x', 31) })).Error);
        Assert.Equal(
            ErrorCode.NameTaken,
            (await _test.OfferAsync(Owner, new ForumTag { Name = "new" }, new ForumTag { Name = "NEW" })).Error);
        Assert.Equal(
            ErrorCode.InvalidRequest,
            (await _test.OfferAsync(Owner, known, new ForumTag { TagId = _test.Solved, Name = "b" })).Error);
        Assert.Equal(3, (await _test.ListOfferedAsync()).Count);
    }

    [Fact]
    public async Task Tags_AreSetByThoseWhoMayEditChannelsAndOnlyForForums()
    {
        AccountId editor = await _test.Servers.AddMemberAsync(
            "Editor",
            [
                TestServers.Level(Permission.Messages, PermissionLevels.MessagesRead),
                TestServers.Level(Permission.Channels, PermissionLevels.ChannelsEdit),
            ]);
        var text = new SetForumTagsRequest { ChannelId = _test.Chat.Channel };

        Assert.Equal(ErrorCode.NotAllowed, (await _test.OfferAsync(Anna)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.OfferAsync(editor, new ForumTag { Name = "new" })).Error);
        Assert.Equal(
            ErrorCode.InvalidRequest,
            await _test.Servers.FailAsync(Owner, new Request { SetForumTags = text }));
    }

    [Fact]
    public async Task Post_IsTaggedByItsAuthorAndByModerators()
    {
        AccountId moderator = await _test.Chat.AddModeratorAsync("Mod");
        ulong post = await _test.PostAsync(Anna, "Sound");

        Assert.Equal(ErrorCode.Unspecified, (await _test.SetTagsAsync(Anna, post, _test.Linux)).Error);
        Assert.Equal(ErrorCode.NotAllowed, (await _test.SetTagsAsync(Ben, post, _test.Solved)).Error);
        Assert.Equal([_test.Linux], (await _test.FindAsync(post)).TagIds);
        Assert.NotEqual(LoggedAction.PostTagsChanged, (await _test.Servers.ReadLogAsync())[0].Action);

        Assert.Equal(ErrorCode.Unspecified, (await _test.SetTagsAsync(moderator, post, _test.Solved)).Error);
        Assert.Equal([_test.Solved], (await _test.FindAsync(post)).TagIds);
        LogEntry entry = (await _test.Servers.ReadLogAsync())[0];
        Assert.Equal((LoggedAction.PostTagsChanged, "Sound"), (entry.Action, entry.Subject));
    }

    [Fact]
    public async Task ForeignTags_AreUnknown()
    {
        (_, ulong[] neighbour) = await _test.Servers.CreateForumAsync("ideas", ["Solved"]);
        ByteString inn = await _test.Servers.CreateServerAsync(Owner, "Inn");
        (_, ulong[] elsewhere) = await _test.Servers.CreateForumAsync("questions", ["Solved"], inn);
        ulong post = await _test.PostAsync(Anna, "Sound");

        foreach (ulong tag in (ulong[])[neighbour[0], elsewhere[0]])
        {
            var list = new ListPostsRequest { ChannelId = _test.Id, TagIds = { tag } };
            var offered = new ForumTag { TagId = tag, Name = "mine" };
            Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(Anna, _test.Write("x", tag)));
            Assert.Equal(ErrorCode.NotFound, (await _test.SetTagsAsync(Anna, post, tag)).Error);
            Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(Anna, new Request { ListPosts = list }));
            Assert.Equal(ErrorCode.NotFound, (await _test.OfferAsync(Owner, offered)).Error);
        }

        Assert.Equal(5, await _test.Chat.CountAsync("forum_tags"));
    }

    [Fact]
    public async Task Post_HasFiveTagsAtMost()
    {
        await _test.OfferAsync(
            Owner,
            [.. Enumerable.Range(0, 6).Select(number => new ForumTag { Name = $"{number}" })]);
        ulong[] tags = [.. (await _test.ListOfferedAsync()).Select(tag => tag.TagId)];

        Assert.Equal(ErrorCode.TooMany, await _test.Servers.FailAsync(Anna, _test.Write("Sound", tags)));
        await _test.PostAsync(Anna, "Sound", tags[..5]);
    }
}
