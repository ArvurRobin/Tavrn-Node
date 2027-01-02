using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol.Messages;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Tests.Chat;

/// <summary>The forum "questions" on the Server "Tavern", with the tags "Solved", "Linux" and "Windows".</summary>
internal sealed class TestForum : IAsyncDisposable
{
    public TestChat Chat { get; } = new();

    public TestServers Servers => Chat.Servers;

    /// <summary>The channel.</summary>
    public ulong Id { get; private set; }

    public ulong Solved { get; private set; }

    public ulong Linux { get; private set; }

    public ulong Windows { get; private set; }

    public async Task OpenAsync()
    {
        await Chat.OpenAsync();
        (Id, ulong[] tags) = await Servers.CreateForumAsync("questions", ["Solved", "Linux", "Windows"]);
        (Solved, Linux, Windows) = (tags[0], tags[1], tags[2]);
    }

    /// <summary>Writes a post, and lets enough time pass that no limit is reached.</summary>
    /// <returns>The ID of the post, which is that of its thread.</returns>
    public async Task<ulong> PostAsync(AccountId author, string title, params ulong[] tags)
    {
        ulong post = (await Servers.SucceedAsync(author, Write(title, tags))).CreatedId;
        Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        return post;
    }

    public Request Write(string title, params ulong[] tags)
    {
        var post = new CreatePostRequest { ChannelId = Id, Title = title, Text = $"About {title}", TagIds = { tags } };
        return new Request { CreatePost = post };
    }

    public Task<ulong> AnswerAsync(AccountId author, ulong post, string text)
    {
        return Chat.SendAsync(author, text, channel: Id, thread: post);
    }

    public Task<Reply> DeleteAsync(AccountId account, ulong post, string reason = "")
    {
        var delete = new DeleteThreadRequest { ThreadId = post, Reason = reason };
        return Servers.AskAsync(account, new Request { DeleteThread = delete });
    }

    public Task<Reply> PinAsync(AccountId account, ulong post, bool isPinned = true)
    {
        var pin = new PinPostRequest { ThreadId = post, IsPinned = isPinned };
        return Servers.AskAsync(account, new Request { PinPost = pin });
    }

    public Task<Reply> CloseAsync(AccountId account, ulong post, bool isClosed = true)
    {
        var close = new ClosePostRequest { ThreadId = post, IsClosed = isClosed };
        return Servers.AskAsync(account, new Request { ClosePost = close });
    }

    public Task<Reply> LoadAsync(AccountId reader, ulong post)
    {
        return Servers.AskAsync(reader, new Request { LoadPost = new LoadPostRequest { ThreadId = post } });
    }

    public Task<Reply> SetTagsAsync(AccountId account, ulong post, params ulong[] tags)
    {
        var set = new SetPostTagsRequest { ThreadId = post, TagIds = { tags } };
        return Servers.AskAsync(account, new Request { SetPostTags = set });
    }

    public async Task<PostList> ListAsync(
        AccountId reader,
        PostOrder order = PostOrder.LastMessage,
        ulong before = 0,
        params ulong[] tags)
    {
        var list = new ListPostsRequest { ChannelId = Id, Order = order, BeforeMessageId = before, TagIds = { tags } };
        return (await Servers.SucceedAsync(reader, new Request { ListPosts = list })).PostList;
    }

    public async Task<string[]> ListTitlesAsync(PostOrder order = PostOrder.LastMessage, params ulong[] tags)
    {
        return [.. (await ListAsync(Chat.Ben, order, before: 0, tags)).Posts.Select(post => post.Thread.Name)];
    }

    /// <summary>Returns a post the way a member sees it.</summary>
    public async Task<Thread> FindAsync(ulong post)
    {
        return (await ListAsync(Chat.Ben)).Posts.Single(one => one.Thread.ThreadId == post).Thread;
    }

    /// <summary>Replaces the tags that the forum offers.</summary>
    public Task<Reply> OfferAsync(AccountId account, params ForumTag[] tags)
    {
        var set = new SetForumTagsRequest { ChannelId = Id, Tags = { tags } };
        return Servers.AskAsync(account, new Request { SetForumTags = set });
    }

    public async Task<IList<ForumTag>> ListOfferedAsync()
    {
        LoadedServer loaded = await Servers.LoadAsync(Chat.Ben);
        return loaded.Access.Channels.Single(channel => channel.ChannelId == Id).Tags;
    }

    public ValueTask DisposeAsync()
    {
        return Chat.DisposeAsync();
    }
}
