using Google.Protobuf;
using Tavrn.Client;
using Tavrn.Protocol.Messages;

namespace Tavrn.TestClient;

/// <summary>
/// Carries out everything about messages on the chosen Server. Each message is shown with its number, which the
/// commands then use.
/// </summary>
internal sealed class ChatCommands
{
    public const string Help = """
        go <channel>                 Chooses the channel that all commands below are about.
        go-thread <thread>           Chooses a thread in it. "go" leads back.
        read [number]                Shows the newest messages, or those before this one, and marks them as read.
        say <text>                   Sends a message. Mention someone with <@account number> or <@everyone>.
        reply <number> <text>, edit <number> <text>
        erase <number> [reason]      Deletes a message. Those of others need a reason.
        react <number> <emoji>, unreact <number> <emoji>, who <number> <emoji>
        pin <number>, unpin <number>, pins
        find <words>                 Searches all channels of the Server.
        poll <question> / <option> / <option>
        vote <number> <options>      The options are counted from 0. Without one, the vote is taken back.
        close-poll <number>
        thread <number> <name>       Starts a thread from a message.
        threads, rename-thread <thread> <name>, delete-thread <thread> <reason>

        post <title> / <text>        Writes a post into the chosen forum. Answer after "go-thread".
        posts [tags]                 Shows the posts of the forum, or only those with all of these tags.
        new-posts [tags]             The same, but sorted by when they were written.
        tag-post <thread> [tags]     Replaces the tags of a post.

        typing, unread, online
        hide, unhide                 Hides your online status from others.
        report <number> <reason>     Reports a message. The number 0 stands for the Server itself.
        reports, decide <report> yes|no <answer>
        notices, dismiss <notice>    What was decided about you or your reports.
        """;

    private readonly NodeClient _client;
    private readonly JoinedServers _servers;
    private readonly ServerCommands _names;
    private ulong _channel;
    private ulong _thread;

    /// <param name="client">The connection to the Node.</param>
    /// <param name="servers">Knows the chosen Server.</param>
    /// <param name="names">Finds the channel that belongs to a name.</param>
    public ChatCommands(NodeClient client, JoinedServers servers, ServerCommands names)
    {
        _client = client;
        _servers = servers;
        _names = names;
    }

    /// <returns>False if there is no such command.</returns>
    /// <exception cref="UnknownNameException">The user has named something that does not exist.</exception>
    public async Task<bool> TryRunAsync(string[] words, CancellationToken stop)
    {
        switch (words)
        {
            case ["go", string channel]:
                _channel = await _names.FindChannelAsync(channel, stop);
                _thread = 0;
                Console.WriteLine("Done.");
                return true;

            case ["go-thread", string thread]:
                _thread = ParseNumber(thread);
                Console.WriteLine("Done.");
                return true;

            case ["read", .. string[] before]:
                await ReadAsync(before is [string number] ? ParseNumber(number) : 0, stop);
                return true;

            case ["typing"]:
                var typing = new Typing { ServerId = GetServer(), ChannelId = _channel, ThreadId = _thread };
                await _client.ShowTypingAsync(typing, stop);
                return true;
        }

        Request? request = CreateMessageRequest(words)
            ?? CreatePollOrThreadRequest(words)
            ?? await CreatePostRequestAsync(words, stop)
            ?? CreateOther(words);
        if (request is null)
        {
            return false;
        }

        request.ServerId = GetServer();
        ChatAnswers.Show(await _client.ChangeAsync(request, stop));
        return true;
    }

    /// <exception cref="UnknownNameException">It is none.</exception>
    public static ulong ParseNumber(string word)
    {
        return ulong.TryParse(word.TrimStart('#'), out ulong number)
            ? number
            : throw new UnknownNameException($"\"{word}\" is no number.");
    }

    private static string Join(string[] words)
    {
        return string.Join(' ', words);
    }

    private Request? CreateMessageRequest(string[] words)
    {
        return words switch
        {
            ["say", .. string[] text] => Send(Join(text)),
            ["reply", string number, .. string[] text] => Send(Join(text), replyTo: ParseNumber(number)),
            ["edit", string number, .. string[] text] => new Request
            {
                EditMessage = new EditMessageRequest { MessageId = ParseNumber(number), Text = Join(text) },
            },
            ["erase", string number, .. string[] reason] => new Request
            {
                DeleteMessage = new DeleteMessageRequest { MessageId = ParseNumber(number), Reason = Join(reason) },
            },
            ["react" or "unreact", string number, string emoji] => new Request
            {
                React = new ReactRequest
                {
                    MessageId = ParseNumber(number),
                    Emoji = emoji,
                    IsSet = words[0] == "react",
                },
            },
            ["who", string number, string emoji] => new Request
            {
                ListReactions = new ListReactionsRequest { MessageId = ParseNumber(number), Emoji = emoji },
            },
            ["pin" or "unpin", string number] => new Request
            {
                PinMessage = new PinMessageRequest { MessageId = ParseNumber(number), IsPinned = words[0] == "pin" },
            },
            ["pins"] => new Request { LoadPins = new LoadPinsRequest { ChannelId = _channel, ThreadId = _thread } },
            ["find", .. string[] text] => new Request
            {
                SearchMessages = new SearchMessagesRequest { Words = Join(text) },
            },
            _ => null,
        };
    }

    private Request? CreatePollOrThreadRequest(string[] words)
    {
        return words switch
        {
            ["poll", .. string[] text] => StartPoll(Join(text).Split(" / ")),
            ["vote", string number, .. string[] options] => new Request
            {
                Vote = new VoteRequest
                {
                    MessageId = ParseNumber(number),
                    Options = { options.Select(option => (uint)ParseNumber(option)) },
                },
            },
            ["close-poll", string number] =>
                new Request { ClosePoll = new ClosePollRequest { MessageId = ParseNumber(number) } },
            ["thread", string number, .. string[] name] => new Request
            {
                StartThread = new StartThreadRequest { MessageId = ParseNumber(number), Name = Join(name) },
            },
            ["threads"] => new Request { ListThreads = new ListThreadsRequest { ChannelId = _channel } },
            ["rename-thread", string thread, .. string[] name] => new Request
            {
                RenameThread = new RenameThreadRequest { ThreadId = ParseNumber(thread), Name = Join(name) },
            },
            ["delete-thread", string thread, .. string[] reason] => new Request
            {
                DeleteThread = new DeleteThreadRequest { ThreadId = ParseNumber(thread), Reason = Join(reason) },
            },
            _ => null,
        };
    }

    private async Task<Request?> CreatePostRequestAsync(string[] words, CancellationToken stop)
    {
        switch (words)
        {
            case ["post", .. string[] text] when Join(text).Split(" / ", count: 2) is [string title, string body]:
                var post = new CreatePostRequest { ChannelId = _channel, Title = title, Text = body };
                return new Request { CreatePost = post };

            case ["posts" or "new-posts", .. string[] tags]:
                var list = new ListPostsRequest
                {
                    ChannelId = _channel,
                    Order = words[0] == "posts" ? PostOrder.LastMessage : PostOrder.Newest,
                    TagIds = { await _names.FindTagsAsync(_channel, tags, stop) },
                };
                return new Request { ListPosts = list };

            case ["tag-post", string thread, .. string[] tags]:
                var set = new SetPostTagsRequest
                {
                    ThreadId = ParseNumber(thread),
                    TagIds = { await _names.FindTagsAsync(_channel, tags, stop) },
                };
                return new Request { SetPostTags = set };

            default:
                return null;
        }
    }

    private static Request? CreateOther(string[] words)
    {
        return words switch
        {
            ["unread"] => new Request { LoadUnread = new LoadUnreadRequest() },
            ["online"] => new Request { ListOnline = new ListOnlineRequest() },
            ["hide" or "unhide"] => new Request
            {
                HideOnlineStatus = new HideOnlineStatusRequest { IsHidden = words[0] == "hide" },
            },
            ["report", string number, .. string[] reason] =>
                new Request { Report = new ReportRequest { MessageId = ParseNumber(number), Reason = Join(reason) } },
            ["reports"] => new Request { ListReports = new ListReportsRequest() },
            ["decide", string report, "yes" or "no", .. string[] answer] => new Request
            {
                DecideReport = new DecideReportRequest
                {
                    ReportId = ParseNumber(report),
                    IsUpheld = words[2] == "yes",
                    Answer = Join(answer),
                },
            },
            ["notices"] => new Request { ListNotices = new ListNoticesRequest() },
            ["dismiss", string notice] =>
                new Request { DismissNotice = new DismissNoticeRequest { NoticeId = ParseNumber(notice) } },
            _ => null,
        };
    }

    private Request StartPoll(string[] parts)
    {
        Request request = Send(parts[0]);
        request.SendMessage.Poll = new NewPoll { Options = { parts[1..] } };
        return request;
    }

    /// <summary>Creates a message for the chosen channel.</summary>
    /// <param name="text">Can be empty if it gets a file or an item.</param>
    /// <param name="replyTo">The message that it answers, or 0.</param>
    /// <param name="item">The sticker or GIF, or 0.</param>
    public Request Send(string text, ulong replyTo = 0, ulong item = 0)
    {
        var send = new SendMessageRequest
        {
            ChannelId = _channel,
            ThreadId = _thread,
            Text = text,
            ReplyToId = replyTo,
            ItemId = item,
        };
        return new Request { SendMessage = send };
    }

    private async Task ReadAsync(ulong before, CancellationToken stop)
    {
        var load = new LoadMessagesRequest { ChannelId = _channel, ThreadId = _thread, BeforeMessageId = before };
        var request = new Request { ServerId = GetServer(), LoadMessages = load };
        Reply reply = await _client.SendAsync(request, stop);
        ChatAnswers.Show(reply);
        if (reply.MessagePage?.Messages is not [.., Message last])
        {
            return;
        }

        var mark = new MarkReadRequest { ChannelId = _channel, ThreadId = _thread, MessageId = last.MessageId };
        await _client.SendAsync(new Request { ServerId = GetServer(), MarkRead = mark }, stop);
    }

    private ByteString GetServer()
    {
        return _servers.Chosen ?? ByteString.Empty;
    }
}
