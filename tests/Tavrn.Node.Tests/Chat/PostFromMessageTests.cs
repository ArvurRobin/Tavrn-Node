using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>Posts that are created from a message in a text channel, and the mark that the message gets.</summary>
public sealed class PostFromMessageTests : IAsyncLifetime
{
    private readonly TestForum _test = new();

    private TestServers Servers => _test.Servers;

    private AccountId Anna => _test.Chat.Anna;

    private AccountId Ben => _test.Chat.Ben;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Post_ShowsTheMessageAndTheMessageLinksToThePost()
    {
        ulong message = await _test.Chat.SendAsync(Anna, "My sound is gone");
        ulong id = await CreateAsync(Ben, message, "Sound");

        CreatedPost mark = Assert.Single((await _test.Chat.ReadAsync(Anna, message)).CreatedPosts);
        Assert.Equal((id, _test.Id), (mark.ThreadId, mark.ChannelId));

        Post post = (await _test.LoadAsync(Anna, mark.ThreadId)).Post;
        Assert.Equal(("Sound", (ulong)Ben.Value), (post.Thread.Name, post.Thread.CreatedBy));
        Assert.Equal((message, _test.Chat.Channel), (post.Thread.SourceMessageId, post.Thread.SourceChannelId));
        Assert.Equal(("My sound is gone", "Anna"), (post.SourceMessage.Text, post.SourceMessage.AuthorName));
        Assert.Equal(("", "Ben"), (post.FirstMessage.Text, post.FirstMessage.AuthorName));
        Assert.Equal(post, Assert.Single((await _test.ListAsync(Anna)).Posts));
    }

    [Fact]
    public async Task Post_FollowsWhatHappensToTheMessage()
    {
        ulong message = await _test.Chat.SendAsync(Anna, "My sound is gone");
        ulong id = await CreateAsync(Ben, message, "Sound");

        await _test.Chat.EditAsync(Anna, message, "Solved");
        Assert.Equal("Solved", (await _test.LoadAsync(Ben, id)).Post.SourceMessage.Text);

        await _test.Chat.DeleteAsync(Anna, message);
        Message deleted = (await _test.LoadAsync(Ben, id)).Post.SourceMessage;
        Assert.Equal((true, "", 0ul), (deleted.IsDeleted, deleted.Text, deleted.AuthorId));
    }

    [Fact]
    public async Task DeletedPost_TakesTheMarkAlong()
    {
        ulong message = await _test.Chat.SendAsync(Anna, "My sound is gone");
        ulong id = await CreateAsync(Ben, message, "Sound");

        Assert.Equal(ErrorCode.Unspecified, (await _test.DeleteAsync(Ben, id)).Error);

        Message left = await _test.Chat.ReadAsync(Anna, message);
        Assert.Equal("My sound is gone", left.Text);
        Assert.Empty(left.CreatedPosts);
    }

    [Fact]
    public async Task MessageOfAHiddenChannel_IsOnlyShownToThoseWhoCanReadIt()
    {
        ulong hidden = await _test.Chat.CreateHiddenChannelAsync("staff");
        ulong message = await _test.Chat.SendAsync(_test.Chat.Owner, "Secret", hidden);
        ulong id = await CreateAsync(_test.Chat.Owner, message, "News");

        Assert.Equal("Secret", (await _test.LoadAsync(_test.Chat.Owner, id)).Post.SourceMessage.Text);
        Assert.Null((await _test.LoadAsync(Ben, id)).Post.SourceMessage);
        Assert.Null(Assert.Single((await _test.ListAsync(Ben)).Posts).SourceMessage);

        // Nobody can find out that way what is in a hidden channel.
        ulong other = await _test.Chat.SendAsync(_test.Chat.Owner, "Another secret", hidden);
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Ben, Write(other, "Mine")));
    }

    [Fact]
    public async Task PostInAHiddenForum_KeepsItsTitleToItself()
    {
        ulong message = await _test.Chat.SendAsync(Anna, "Spam");
        ulong id = await CreateAsync(_test.Chat.Owner, message, "What do we do with Anna?");
        var rule = new ChannelRule
        {
            AccountId = (ulong)Anna.Value,
            Levels = { TestServers.Level(Permission.Messages, level: 0) },
        };
        await Servers.SetRuleAsync(_test.Id, rule);

        // The mark is the same for everyone. Anna's app does not know the forum that it names, and cannot load the post.
        Message marked = await _test.Chat.ReadAsync(Anna, message);
        Assert.DoesNotContain("What", marked.ToString(), StringComparison.Ordinal);
        Assert.Equal(ErrorCode.NotFound, (await _test.LoadAsync(Anna, id)).Error);
    }

    [Fact]
    public async Task Message_HasOnePostInEachForum()
    {
        ulong message = await _test.Chat.SendAsync(Anna, "Topic");
        await CreateAsync(Anna, message, "First");

        Assert.Equal(ErrorCode.TooMany, await Servers.FailAsync(Ben, Write(message, "Second")));

        await _test.Chat.CreatePostFromAsync(Ben, message, "Elsewhere");
        Assert.Equal(2, (await _test.Chat.ReadAsync(Anna, message)).CreatedPosts.Count);
    }

    [Fact]
    public async Task Post_OnlyComesFromMessagesOutsideOfForumsAndGoesIntoAForum()
    {
        ulong post = await _test.PostAsync(Anna, "Sound");
        ulong answer = await _test.AnswerAsync(Ben, post, "Is it muted?");
        Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Ben, Write(answer, "Mute")));

        ulong message = await _test.Chat.SendAsync(Anna, "Topic");
        Request elsewhere = Write(message, "Talk");
        elsewhere.CreatePost.ChannelId = _test.Chat.Channel;
        Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Anna, elsewhere));
    }

    private Request Write(ulong message, string title)
    {
        var post = new CreatePostRequest { ChannelId = _test.Id, Title = title, SourceMessageId = message };
        return new Request { CreatePost = post };
    }

    private async Task<ulong> CreateAsync(AccountId author, ulong message, string title)
    {
        ulong post = (await Servers.SucceedAsync(author, Write(message, title))).CreatedId;
        Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        return post;
    }
}
