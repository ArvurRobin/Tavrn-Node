using System.Net.WebSockets;
using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Gateway;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

public sealed class LiveGatewayTests : IAsyncLifetime
{
    private readonly TestGateway _test = new();
    private AccountId _anna;
    private Session _annasPhone = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
        _annasPhone = await _test.StartSessionAsync(_anna, TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Hello_OfANewApp_GetsTheCurrentStateAndNoOldEvents()
    {
        long last = await _test.AddEventAsync(_anna, TestEnd);

        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        NodeHello hello = await app.SayHelloAsync(TestEnd);

        Assert.Equal("Anna", hello.Account.Username);
        Assert.Equal((ulong)_anna.Value, hello.Account.AccountId);
        Assert.False(hello.Account.IsNodeAdmin);
        Assert.False(hello.IsResumed);
        Assert.True(hello.LastEventId <= (ulong)last);
        Assert.Equal(ProtocolVersion.Current, hello.ProtocolVersion);
    }

    [Theory]
    [InlineData(0, 0, GoodbyeReason.AppOutdated)]
    [InlineData(1000, 1000, GoodbyeReason.NodeOutdated)]
    public async Task Hello_WithAVersionThatDoesNotFit_NamesTheSideThatNeedsAnUpdate(
        uint version,
        uint oldestSupported,
        GoodbyeReason expected)
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        var hello = new AppHello { ProtocolVersion = version, OldestProtocolVersion = oldestSupported };
        await app.SendAsync(new AppMessage { Hello = hello }, TestEnd);

        Assert.Equal(expected, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Fact]
    public async Task FirstMessage_ThatIsNoHello_EndsTheConnection()
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SendAsync(new AppMessage { Request = CreateRename("Bert", "1") }, TestEnd);

        Assert.Equal(GoodbyeReason.InvalidMessage, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Theory]
    [InlineData(WebSocketMessageType.Text, 5)]
    [InlineData(WebSocketMessageType.Binary, 5)]
    [InlineData(WebSocketMessageType.Binary, ConnectionRules.LargestAppMessageBytes + 1)]
    [InlineData(WebSocketMessageType.Binary, 1_000_000)]
    public async Task Message_ThatIsNoneOrTooLarge_EndsTheConnection(WebSocketMessageType type, int length)
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);
        byte[] nonsense = new byte[length];
        // Text has to be valid text, or the WebSocket itself refuses it.
        Array.Fill(nonsense, type == WebSocketMessageType.Text ? (byte)'a' : (byte)0xFF);
        await app.SendAsync(nonsense, type, TestEnd);

        Assert.Equal(GoodbyeReason.InvalidMessage, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Fact]
    public async Task ChangeUsername_IsAnsweredAndAnnouncedOnEveryDevice()
    {
        Session laptop = await _test.StartSessionAsync(_anna, TestEnd);
        TestApp phoneApp = await _test.ConnectAsync(_annasPhone, TestEnd);
        TestApp laptopApp = await _test.ConnectAsync(laptop, TestEnd);
        await phoneApp.SayHelloAsync(TestEnd);
        await laptopApp.SayHelloAsync(TestEnd);

        await phoneApp.SendAsync(
            new AppMessage { Request = CreateRename("Annika", _test.Accounts.ShowCode()) },
            TestEnd);

        // The reply and the event can come in any order.
        NodeMessage[] onPhone = [await phoneApp.ReceiveAsync(TestEnd), await phoneApp.ReceiveAsync(TestEnd)];
        Reply reply = onPhone.Single(message => message.Reply is not null).Reply;
        Assert.Equal(7u, reply.RequestId);
        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        Assert.Contains(onPhone, message => message.Event?.AccountChanged?.Username == "Annika");
        Assert.Equal("Annika", (await laptopApp.ReceiveAsync(TestEnd)).Event.AccountChanged.Username);
    }

    [Fact]
    public async Task ChangeUsername_RepeatedAfterALostConnection_HappensOnceAndGetsTheSameAnswer()
    {
        Request request = CreateRename("Annika", _test.Accounts.ShowCode());
        TestApp first = await _test.ConnectAsync(_annasPhone, TestEnd);
        NodeHello hello = await first.SayHelloAsync(TestEnd);
        await first.SendAsync(new AppMessage { Request = request }, TestEnd);

        // The first connection breaks without having read its reply. The Node may still be busy with the request.
        first.Abort();
        TestApp second = await _test.ConnectAsync(_annasPhone, TestEnd);
        await second.SayHelloAsync(TestEnd);
        await second.SendAsync(new AppMessage { Request = request }, TestEnd);
        Reply reply = await ReceiveReplyAsync(second);

        // The code works only once, so without recognising the repeat, this would be "wrong code".
        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        long changes = await CountAsync(
            $"SELECT COUNT(*) FROM event_log WHERE kind = 1 AND event_id > {hello.LastEventId}");
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task ChangeUsername_ToATakenName_GetsTheSameRefusalWhenRepeated()
    {
        await _test.Accounts.SignUpAsync("Bert", TestEnd);
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);
        Request request = CreateRename("Bert", _test.Accounts.ShowCode());

        Assert.Equal(ErrorCode.UsernameTaken, (await app.AskAsync(request, TestEnd)).Error);
        Assert.Equal(ErrorCode.UsernameTaken, (await app.AskAsync(request, TestEnd)).Error);
    }

    [Fact]
    public async Task ActionOfSomeoneElse_IsNotRecognisedAsOwn()
    {
        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);
        Session bertsPhone = await _test.StartSessionAsync(bert, TestEnd);
        TestApp annasApp = await _test.ConnectAsync(_annasPhone, TestEnd);
        TestApp bertsApp = await _test.ConnectAsync(bertsPhone, TestEnd);
        await annasApp.SayHelloAsync(TestEnd);
        await bertsApp.SayHelloAsync(TestEnd);
        Request request = CreateRename("Annika", _test.Accounts.ShowCode());
        await annasApp.SendAsync(new AppMessage { Request = request }, TestEnd);
        Assert.Equal(ErrorCode.Unspecified, (await ReceiveReplyAsync(annasApp)).Error);

        request.ChangeUsername.Code = "wrong";
        Assert.Equal(ErrorCode.WrongCode, (await bertsApp.AskAsync(request, TestEnd)).Error);
    }

    [Fact]
    public async Task Request_ThatMakesNoSense_IsRefusedWithTheReason()
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);

        Request withoutActionId = CreateRename("Annika", "1");
        withoutActionId.ActionId = ByteString.Empty;
        Assert.Equal(ErrorCode.InvalidRequest, (await app.AskAsync(withoutActionId, TestEnd)).Error);

        var aboutAServer = new Request
        {
            ServerId = ByteString.CopyFrom(new byte[16]),
            LoadServer = new LoadServerRequest(),
        };
        Assert.Equal(ErrorCode.NotFound, (await app.AskAsync(aboutAServer, TestEnd)).Error);

        Assert.Equal(ErrorCode.UnknownRequest, (await app.AskAsync(new Request(), TestEnd)).Error);
        Assert.Equal(ErrorCode.InvalidUsername, (await app.AskAsync(CreateRename("!", "1"), TestEnd)).Error);
        Assert.Equal(ErrorCode.WrongCode, (await app.AskAsync(CreateRename("Annika", "1"), TestEnd)).Error);
    }

    [Fact]
    public async Task Requests_InTooShortTime_AreRefusedUntilTimeHasPassed()
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);
        for (int i = 0; i < RequestLimit.MostAtOnce; i++)
        {
            Assert.Equal(ErrorCode.UnknownRequest, (await app.AskAsync(new Request(), TestEnd)).Error);
        }

        Reply refused = await app.AskAsync(new Request { RequestId = 5 }, TestEnd);
        _test.Accounts.Clock.Now += TimeSpan.FromSeconds(refused.WaitSeconds);
        Reply later = await app.AskAsync(new Request(), TestEnd);

        Assert.Equal((ErrorCode.TryAgain, 1u, 5u), (refused.Error, refused.WaitSeconds, refused.RequestId));
        Assert.Equal(ErrorCode.UnknownRequest, later.Error);
    }

    [Fact]
    public async Task Logout_EndsOnlyTheConnectionOfThatDevice()
    {
        Session laptop = await _test.StartSessionAsync(_anna, TestEnd);
        TestApp phoneApp = await _test.ConnectAsync(_annasPhone, TestEnd);
        TestApp laptopApp = await _test.ConnectAsync(laptop, TestEnd);
        await phoneApp.SayHelloAsync(TestEnd);
        await laptopApp.SayHelloAsync(TestEnd);

        await _test.Accounts.Sessions.EndAsync(_annasPhone, TestEnd);

        Assert.Equal(GoodbyeReason.SessionEnded, await phoneApp.ReceiveGoodbyeAsync(TestEnd));
        Assert.NotNull((await laptopApp.ReceiveAsync(TestEnd)).Event.SessionsChanged);
        Assert.Equal(ErrorCode.UnknownRequest, (await laptopApp.AskAsync(new Request(), TestEnd)).Error);
    }

    [Fact]
    public async Task Suspension_EndsAllConnectionsOfTheAccount()
    {
        AccountId nodeAdmin = await _test.Accounts.CreateNodeAdminAsync("Robin", TestEnd);
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);

        await _test.Accounts.Care.SuspendAsync(nodeAdmin, _anna, "Spam", TestEnd);

        Assert.Equal(GoodbyeReason.SessionEnded, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Fact]
    public async Task Hello_AfterTheDeviceWasLoggedOut_IsRefused()
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await _test.Accounts.Sessions.EndAsync(_annasPhone, TestEnd);
        await app.SendAsync(new AppMessage { Hello = CreateHello() }, TestEnd);

        Assert.Equal(GoodbyeReason.SessionEnded, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Fact]
    public async Task Connections_AboveTheLimitOfTheAccount_AreRefused()
    {
        for (int i = 0; i < LiveConnections.MostPerAccount; i++)
        {
            await (await _test.ConnectAsync(_annasPhone, TestEnd)).SayHelloAsync(TestEnd);
        }

        Assert.False(_test.Connections.CanAdd(_anna));
        TestApp oneTooMany = await _test.ConnectAsync(_annasPhone, TestEnd);
        await oneTooMany.NodeSide.WaitAsync(TestEnd);

        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);
        Assert.True(_test.Connections.CanAdd(bert));
    }

    [Fact]
    public async Task Close_SaysGoodbyeAndAcceptsNobodyElse()
    {
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);

        _test.Connections.Close();

        Assert.Equal(GoodbyeReason.NodeStopping, await app.ReceiveGoodbyeAsync(TestEnd));
        Assert.False(_test.Connections.CanAdd(_anna));
        Assert.Empty(_test.Connections.ListAll());
    }

    [Fact]
    public async Task App_ThatDoesNotRead_IsDisconnectedWithoutHoldingUpOthers()
    {
        Session laptop = await _test.StartSessionAsync(_anna, TestEnd);
        TestApp slow = await _test.ConnectAsync(_annasPhone, TestEnd);
        TestApp quick = await _test.ConnectAsync(laptop, TestEnd);
        await slow.SayHelloAsync(TestEnd);
        await quick.SayHelloAsync(TestEnd);
        LiveConnection slowConnection = _test.Connections.List(_anna).Single(one => one.Session.Id == _annasPhone.Id);

        // Together more than the network itself can hold between the two programs.
        byte[] message = new byte[100_000];
        for (int i = 0; i < 2 * LiveConnection.MostWaiting; i++)
        {
            slowConnection.Send(message);
        }

        await slow.NodeSide.WaitAsync(TimeSpan.FromSeconds(10), TestEnd);
        long eventId = await _test.AddEventAsync(_anna, TestEnd);
        Assert.Equal((ulong)eventId, (await quick.ReceiveAsync(TestEnd)).Event.EventId);
    }

    [Fact]
    public async Task App_ThatIsFarBehind_GetsNoFurtherAnswersUntilItHasRead()
    {
        // Together more than the network itself can hold between the two programs.
        const int Messages = 200;
        var large = new Reply { CreatedServerId = ByteString.CopyFrom(new byte[100_000]) };
        byte[] message = new NodeMessage { Reply = large }.ToByteArray();
        TestApp app = await _test.ConnectAsync(_annasPhone, TestEnd);
        await app.SayHelloAsync(TestEnd);
        LiveConnection connection = Assert.Single(_test.Connections.List(_anna));

        await connection.WaitForSlowDeviceAsync(TestEnd);
        for (int i = 0; i < Messages; i++)
        {
            connection.Send(message);
        }

        Task waiting = connection.WaitForSlowDeviceAsync(TestEnd).AsTask();
        await Task.Delay(200, TestEnd);
        Assert.False(waiting.IsCompleted);

        for (int i = 0; i < Messages; i++)
        {
            await app.ReceiveAsync(TestEnd);
        }

        await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestEnd);
    }

    private static AppHello CreateHello()
    {
        return new AppHello
        {
            ProtocolVersion = ProtocolVersion.Current,
            OldestProtocolVersion = ProtocolVersion.OldestSupported,
        };
    }

    private static Request CreateRename(string newUsername, string code)
    {
        return new Request
        {
            RequestId = 7,
            ActionId = ByteString.CopyFrom(ActionId.Create().ToByteArray()),
            ChangeUsername = new ChangeUsernameRequest { NewUsername = newUsername, Code = code },
        };
    }

    /// <summary>Skips events, which can arrive before the reply.</summary>
    private static async Task<Reply> ReceiveReplyAsync(TestApp app)
    {
        while (true)
        {
            NodeMessage message = await app.ReceiveAsync(TestEnd);
            if (message.Reply is not null)
            {
                return message.Reply;
            }
        }
    }

    private async Task<long> CountAsync(string sql)
    {
        return (long)await _test.Accounts.ReadAsync(sql, TestEnd);
    }
}
