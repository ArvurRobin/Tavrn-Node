using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>
/// The Server "Tavern" with two members who chat in the channel "general". "Anna" and "Ben" are normal users.
/// </summary>
internal sealed class TestChat : IAsyncDisposable
{
    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public TestServers Servers { get; } = new();

    public AccountId Owner => Servers.Owner;

    public AccountId Anna { get; private set; }

    public AccountId Ben { get; private set; }

    /// <summary>The channel "general".</summary>
    public ulong Channel { get; private set; }

    /// <summary>The forum "talks", which appears together with its first post.</summary>
    public ulong Forum { get; private set; }

    public async Task OpenAsync()
    {
        await Servers.OpenAsync();
        Anna = await Servers.AddMemberAsync("Anna");
        Ben = await Servers.AddMemberAsync("Ben");
        Channel = await Servers.FindFirstChannelAsync();
    }

    /// <summary>Sends a message, and lets enough time pass that no limit is reached.</summary>
    /// <returns>The ID of the message.</returns>
    public async Task<ulong> SendAsync(
        AccountId author,
        string text,
        ulong channel = 0,
        ulong thread = 0,
        ulong replyTo = 0,
        NewPoll? poll = null)
    {
        Reply reply = await Servers.SucceedAsync(author, Write(text, channel, thread, replyTo, poll));
        Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        return reply.CreatedId;
    }

    public Request Write(string text, ulong channel = 0, ulong thread = 0, ulong replyTo = 0, NewPoll? poll = null)
    {
        return new Request
        {
            SendMessage = new SendMessageRequest
            {
                ChannelId = channel == 0 ? Channel : channel,
                ThreadId = thread,
                ReplyToId = replyTo,
                Text = text,
                Poll = poll,
            },
        };
    }

    public Task<Reply> EditAsync(AccountId account, ulong message, string text)
    {
        var edit = new EditMessageRequest { MessageId = message, Text = text };
        return Servers.AskAsync(account, new Request { EditMessage = edit });
    }

    public Task<Reply> DeleteAsync(AccountId account, ulong message, string reason = "")
    {
        var delete = new DeleteMessageRequest { MessageId = message, Reason = reason };
        return Servers.AskAsync(account, new Request { DeleteMessage = delete });
    }

    public Task<Reply> ReactAsync(AccountId account, ulong message, string emoji, bool isSet = true)
    {
        var react = new ReactRequest { MessageId = message, Emoji = emoji, IsSet = isSet };
        return Servers.AskAsync(account, new Request { React = react });
    }

    /// <summary>Creates a post without a text of its own from a message, in the forum "talks".</summary>
    /// <returns>The ID of its thread.</returns>
    public async Task<ulong> CreatePostFromAsync(AccountId account, ulong message, string title)
    {
        if (Forum == 0)
        {
            (Forum, _) = await Servers.CreateForumAsync("talks", []);
        }

        var post = new CreatePostRequest { ChannelId = Forum, Title = title, SourceMessageId = message };
        ulong thread = (await Servers.SucceedAsync(account, new Request { CreatePost = post })).CreatedId;
        Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        return thread;
    }

    public async Task<MessagePage> LoadAsync(
        AccountId reader,
        ulong channel = 0,
        ulong thread = 0,
        ulong before = 0,
        ulong after = 0)
    {
        var load = new LoadMessagesRequest
        {
            ChannelId = channel == 0 ? Channel : channel,
            ThreadId = thread,
            BeforeMessageId = before,
            AfterMessageId = after,
        };
        return (await Servers.SucceedAsync(reader, new Request { LoadMessages = load })).MessagePage;
    }

    /// <summary>Returns a message of the channel the way this member sees it.</summary>
    public async Task<Message> ReadAsync(AccountId reader, ulong message)
    {
        return (await LoadAsync(reader, after: message - 1)).Messages[0];
    }

    /// <summary>Returns the texts that a search finds.</summary>
    public async Task<string[]> SearchAsync(AccountId reader, string words, ulong channel = 0, ulong author = 0)
    {
        MessagePage page = await SearchPageAsync(reader, words, channel, author);
        return [.. page.Messages.Select(message => message.Text)];
    }

    public async Task<MessagePage> SearchPageAsync(
        AccountId reader,
        string words,
        ulong channel = 0,
        ulong author = 0,
        ulong before = 0)
    {
        var search = new SearchMessagesRequest
        {
            Words = words,
            ChannelId = channel,
            AuthorId = author,
            BeforeMessageId = before,
        };
        return (await Servers.SucceedAsync(reader, new Request { SearchMessages = search })).MessagePage;
    }

    /// <summary>Changes a setting of the Server as its Owner.</summary>
    public async Task ChangeSettingAsync(ServerSetting setting, uint value)
    {
        var change = new ChangeSettingRequest { Setting = setting, Value = value };
        await Servers.SucceedAsync(Owner, new Request { ChangeSetting = change });
    }

    /// <summary>Creates a channel that only Admins can read.</summary>
    public async Task<ulong> CreateHiddenChannelAsync(string name)
    {
        var rule = new ChannelRule
        {
            RoleId = await Servers.FindRoleAsync(RoleKind.User),
            Levels = { TestServers.Level(Permission.Messages, level: 0) },
        };
        return await Servers.CreateChannelAsync(name, rule);
    }

    /// <summary>Creates a member who can do everything with the messages of others.</summary>
    public Task<AccountId> AddModeratorAsync(string username)
    {
        return Servers.AddMemberAsync(
            username,
            [
                TestServers.Level(Permission.Messages, PermissionLevels.MessagesSend),
                TestServers.Level(Permission.ModerateMessages, PermissionLevels.ModerateMessagesDelete),
            ]);
    }

    public async Task<IList<Notice>> ListNoticesAsync(AccountId account)
    {
        return await Servers.Accounts.Database.ReadAsync(
            connection => Node.Reports.Notices.List(connection, account),
            TestEnd);
    }

    /// <summary>Counts what is stored, for example to check that nothing is left.</summary>
    public async Task<long> CountAsync(string table)
    {
        return (long)await Servers.Accounts.ReadAsync($"SELECT COUNT(*) FROM {table}", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return Servers.DisposeAsync();
    }
}
