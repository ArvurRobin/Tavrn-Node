using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>The Server "Tavern" with its Owner and one member, both with an app that is connected.</summary>
internal sealed class TestLiveServer : IAsyncDisposable
{
    private readonly Dictionary<TestApp, AccountId> _accounts = [];

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public TestGateway Gateway { get; } = new();

    public ByteString Id { get; private set; } = ByteString.Empty;

    public TestApp Owner { get; private set; } = null!;

    public TestApp Member { get; private set; } = null!;

    public async Task OpenAsync()
    {
        await Gateway.OpenAsync(TestEnd);
        Owner = await ConnectAsync("Owner");
        ServerNumber number = await Gateway.Accounts.CreateServerAsync(GetAccount(Owner), "Tavern", TestEnd);
        ServerRow? row = await Gateway.Accounts.Database.ReadAsync(
            connection => ServerStore.Read(connection, number),
            TestEnd);
        Id = ByteString.CopyFrom(row!.Id.ToByteArray());
        await ReceiveAsync(Owner, Event.ContentOneofCase.ServerChanged);

        Member = await ConnectAsync("Member");
        await SucceedAsync(Member, new Request { JoinServer = new JoinServerRequest() });
        await ReceiveAsync(Member, Event.ContentOneofCase.ServerChanged);
    }

    public AccountId GetAccount(TestApp app)
    {
        return _accounts[app];
    }

    /// <summary>Signs someone up and connects a first app.</summary>
    public async Task<TestApp> ConnectAsync(string username)
    {
        return await ConnectAsync(await Gateway.Accounts.SignUpAsync(username, TestEnd));
    }

    /// <summary>Connects one more app of an account.</summary>
    public async Task<TestApp> ConnectAsync(AccountId account)
    {
        TestApp app = await Gateway.ConnectAsync(await Gateway.StartSessionAsync(account, TestEnd), TestEnd);
        await app.SayHelloAsync(TestEnd);
        _accounts.Add(app, account);
        return app;
    }

    public async Task<LoadedServer> LoadAsync(TestApp app)
    {
        return (await SucceedAsync(app, new Request { LoadServer = new LoadServerRequest() })).LoadedServer;
    }

    /// <summary>Sends a request with a connection of its own, so that no event gets lost while waiting.</summary>
    public async Task<Reply> SucceedAsync(TestApp app, Request request)
    {
        request.ServerId = Id;
        request.ActionId = ByteString.CopyFrom(ActionId.Create().ToByteArray());
        Session session = await Gateway.Accounts.StartSessionAsync(GetAccount(app), TestEnd);
        TestApp own = await Gateway.ConnectAsync(session, TestEnd);
        await own.SayHelloAsync(TestEnd);
        await own.SendAsync(new AppMessage { Request = request }, TestEnd);
        NodeMessage message;
        do
        {
            message = await own.ReceiveAsync(TestEnd);
        }
        while (message.Reply is null);

        own.Abort();
        Assert.Equal(ErrorCode.Unspecified, message.Reply.Error);
        return message.Reply;
    }

    /// <summary>Waits for an event of this kind, and passes over others.</summary>
    public static async Task<Event> ReceiveAsync(TestApp app, Event.ContentOneofCase content)
    {
        return (await ReceiveAsync(app, message => message.Event?.ContentCase == content)).Event;
    }

    /// <summary>Waits for a signal of this kind, and passes over everything else.</summary>
    public static async Task<NodeSignal> ReceiveAsync(TestApp app, NodeSignal.ContentOneofCase content)
    {
        return (await ReceiveAsync(app, message => message.Signal?.ContentCase == content)).Signal;
    }

    public ValueTask DisposeAsync()
    {
        return Gateway.DisposeAsync();
    }

    private static async Task<NodeMessage> ReceiveAsync(TestApp app, Predicate<NodeMessage> isExpected)
    {
        while (true)
        {
            NodeMessage message = await app.ReceiveAsync(TestEnd).WaitAsync(TimeSpan.FromSeconds(20), TestEnd);
            if (isExpected(message))
            {
                return message;
            }
        }
    }
}
