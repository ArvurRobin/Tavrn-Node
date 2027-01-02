using System.Text.Json.Nodes;
using Google.Protobuf;
using Tavrn.Client;
using Tavrn.Protocol.Messages;
using Xunit;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>
/// Two people chat through the finished program with real clients, and use each kind of message once.
/// </summary>
public sealed class ChatClientTests : IAsyncLifetime
{
    private readonly RunningNode _node = new();
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
    private readonly TestListener _robinHears = new();
    private readonly TestListener _annaHears = new();
    private NodeChannel _channel = null!;
    private NodeClient _robin = null!;
    private NodeClient _anna = null!;
    private ByteString _server = ByteString.Empty;
    private ulong _general;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
        string[] robinsCodes = await _node.SetUpAsync(TestEnd);
        string[] annasCodes = await _node.SignUpAsync("anna", TestEnd);
        _channel = await _node.OpenChannelAsync(TestEnd);
        string robinsKey = await LogInAsync("Robin", robinsCodes[0]);
        await ApproveAsync(robinsKey);
        _robin = await ConnectAsync(robinsKey, _robinHears);
        _anna = await ConnectAsync(await LogInAsync("anna", annasCodes[0]), _annaHears);

        var invite = new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } };
        string code = (await AskAsync(_robin, invite)).CreatedInvite.Code;
        await AskAsync(_anna, new Request { JoinServer = new JoinServerRequest { InviteCode = code } });
        Reply loaded = await AskAsync(_anna, new Request { LoadServer = new LoadServerRequest() });
        _general = loaded.LoadedServer.Access.Channels.Single(channel => channel.Name == "general").ChannelId;
    }

    public ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _stop.Dispose();
        _channel.Dispose();
        _node.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task TwoPeople_ChatWithEverythingThatAMessageCanDo()
    {
        ulong question = await SendAsync(_robin, "Who brings the pizza?");
        Assert.Equal("Who brings the pizza?", (await HearAsync(_annaHears, IsMessage)).MessageChanged.Text);
        await HearAsync(_robinHears, IsMessage);

        await _anna.ShowTypingAsync(new Typing { ServerId = _server, ChannelId = _general }, TestEnd);
        NodeSignal signal;
        do
        {
            signal = await _robinHears.Signals.ReceiveAsync(TestEnd);
        }
        while (signal.Typing is null);

        var answer = new SendMessageRequest { ChannelId = _general, Text = "I do", ReplyToId = question };
        await AskAsync(_anna, new Request { SendMessage = answer });
        Assert.Equal(question, (await HearAsync(_robinHears, IsMessage)).MessageChanged.ReplyToId);

        await AskAsync(
            _anna,
            new Request { React = new ReactRequest { MessageId = question, Emoji = "🍕", IsSet = true } });
        Message withReaction = (await HearAsync(_robinHears, IsMessage)).MessageChanged;
        Assert.Equal("🍕", Assert.Single(withReaction.Reactions).Emoji);

        Reply found = await AskAsync(
            _robin,
            new Request { SearchMessages = new SearchMessagesRequest { Words = "pizz" } });
        Assert.Equal(question, Assert.Single(found.MessagePage.Messages).MessageId);
    }

    [Fact]
    public async Task TwoPeople_VoteAndTalkInAThread()
    {
        var poll = new SendMessageRequest
        {
            ChannelId = _general,
            Text = "When?",
            Poll = new NewPoll { Options = { "Friday", "Saturday" } },
        };
        ulong message = (await AskAsync(_robin, new Request { SendMessage = poll })).CreatedId;
        await HearAsync(_robinHears, IsMessage);
        await AskAsync(_anna, new Request { Vote = new VoteRequest { MessageId = message, Options = { 1 } } });
        Poll result = (await HearAsync(_robinHears, IsMessage)).MessageChanged.Poll;
        Assert.Equal([0u, 1u], result.Options.Select(option => option.Votes));

        var create = new CreateChannelRequest { Kind = ChannelKind.Forum, Name = "plans" };
        ulong forum = (await AskAsync(_robin, new Request { CreateChannel = create })).CreatedId;
        var post = new CreatePostRequest { ChannelId = forum, Title = "Details", SourceMessageId = message };
        ulong thread = (await AskAsync(_robin, new Request { CreatePost = post })).CreatedId;
        Thread seen = (await HearAsync(_annaHears, change => change.ThreadChanged is not null)).ThreadChanged;
        Assert.Equal((thread, "Details"), (seen.ThreadId, seen.Name));

        var inside = new SendMessageRequest { ChannelId = forum, ThreadId = thread, Text = "At eight" };
        await AskAsync(_robin, new Request { SendMessage = inside });
        Event heard = await HearAsync(_annaHears, change => change.MessageChanged?.Text == "At eight");
        Assert.Equal(thread, heard.MessageChanged.ThreadId);
    }

    private static bool IsMessage(Event change)
    {
        return change.MessageChanged is not null;
    }

    private static async Task<Event> HearAsync(TestListener listener, Predicate<Event> isExpected)
    {
        while (true)
        {
            Event change = await listener.Events.ReceiveAsync(TestEnd);
            if (isExpected(change))
            {
                return change;
            }
        }
    }

    private async Task<ulong> SendAsync(NodeClient client, string text)
    {
        var send = new SendMessageRequest { ChannelId = _general, Text = text };
        return (await AskAsync(client, new Request { SendMessage = send })).CreatedId;
    }

    private async Task<Reply> AskAsync(NodeClient client, Request request)
    {
        request.ServerId = _server;
        Reply reply = await client.ChangeAsync(request, TestEnd);
        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        return reply;
    }

    private async Task<string> LogInAsync(string username, string code)
    {
        LoginAnswer answer =
            await NodeLogin.LogInAsync(_channel, username, RunningNode.Password, code, "Test", TestEnd);
        return answer.SessionKey!;
    }

    private async Task<NodeClient> ConnectAsync(string sessionKey, TestListener listener)
    {
        var client = new NodeClient(_channel, sessionKey, seenEvents: null, listener);
        _ = client.RunAsync(_stop.Token);
        NodeHello hello = await listener.Hellos.ReceiveAsync(TestEnd);
        if (hello.Servers is [JoinedServer first, ..])
        {
            _server = first.Server.ServerId;
        }

        return client;
    }

    /// <summary>Lets the only person who waits for approval in.</summary>
    private async Task ApproveAsync(string nodeAdminKey)
    {
        _node.Browser.DefaultRequestHeaders.Add("Authorization", $"Bearer {nodeAdminKey}");
        JsonNode state = JsonNode.Parse(await _node.Browser.GetStringAsync("/api/admin", TestEnd))!;
        var approval = new JsonObject { ["accountId"] = (long)state["waitingAccounts"]![0]!["accountId"]! };
        await _node.SendAsync("/api/admin/accounts/approve", approval, TestEnd);
        _node.Browser.DefaultRequestHeaders.Remove("Authorization");
    }
}
