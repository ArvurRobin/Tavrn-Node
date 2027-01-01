using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>Checks which members hear of a change on their Server, and what each of them is told.</summary>
public sealed class ServerEventTests : IAsyncLifetime
{
    private readonly TestGateway _test = new();
    private readonly Dictionary<TestApp, AccountId> _accounts = [];
    private ByteString _server = ByteString.Empty;
    private TestApp _owner = null!;
    private TestApp _member = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _owner = await ConnectAsync("Owner");
        ServerNumber number = await _test.Accounts.CreateServerAsync(_accounts[_owner], "Tavern", TestEnd);
        ServerRow? row = await _test.Accounts.Database.ReadAsync(
            connection => ServerStore.Read(connection, number),
            TestEnd);
        _server = ByteString.CopyFrom(row!.Id.ToByteArray());
        await ReceiveAsync(_owner, Event.ContentOneofCase.ServerChanged);

        _member = await ConnectAsync("Member");
        await SucceedAsync(_member, new Request { JoinServer = new JoinServerRequest() });
        await ReceiveAsync(_member, Event.ContentOneofCase.ServerChanged);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Joining_TellsTheOtherMembers()
    {
        Member joined = (await ReceiveAsync(_owner, Event.ContentOneofCase.MemberChanged)).MemberChanged;

        Assert.Equal("Member", joined.Username);
    }

    [Fact]
    public async Task NewChannel_AppearsAtOnceForThoseWhoSeeIt()
    {
        ulong user = (await LoadAsync(_owner)).Roles.Roles.Single(role => role.Kind == RoleKind.User).RoleId;
        var hidden = new PermissionLevel { Permission = Permission.Messages };
        var create = new CreateChannelRequest
        {
            Kind = ChannelKind.Text,
            Name = "secret",
            Rules = { new ChannelRule { RoleId = user, Levels = { hidden } } },
        };
        await SucceedAsync(_owner, new Request { CreateChannel = create });

        ServerAccess owners = (await ReceiveAsync(_owner, Event.ContentOneofCase.AccessChanged)).AccessChanged;
        Event members = await ReceiveAsync(_member, Event.ContentOneofCase.AccessChanged);

        Assert.Equal(["general", "secret"], owners.Channels.Select(channel => channel.Name));
        Assert.Equal(_server, members.ServerId);
        Assert.Equal(["general"], members.AccessChanged.Channels.Select(channel => channel.Name));
    }

    [Fact]
    public async Task ChangeElsewhere_IsNotHeard()
    {
        TestApp stranger = await ConnectAsync("Stranger");
        await SucceedAsync(_owner, CreateChannel("news"));
        await ReceiveAsync(_member, Event.ContentOneofCase.AccessChanged);

        // The next thing that the stranger hears is about their own Server.
        await _test.Accounts.CreateServerAsync(_accounts[stranger], "Inn", TestEnd);
        NodeMessage next = await stranger.ReceiveAsync(TestEnd);
        Assert.Equal("Inn", next.Event.ServerChanged.Server.Name);
    }

    [Fact]
    public async Task Roles_AreShownWithTheirLevelsOnlyToThoseWhoMayAssignThem()
    {
        var level = new PermissionLevel { Permission = Permission.Messages, Level = 1 };
        var create = new CreateRoleRequest { Name = "Helper", Levels = { level } };
        await SucceedAsync(_owner, new Request { CreateRole = create });

        RoleList owners = (await ReceiveAsync(_owner, Event.ContentOneofCase.RolesChanged)).RolesChanged;
        RoleList members = (await ReceiveAsync(_member, Event.ContentOneofCase.RolesChanged)).RolesChanged;

        Assert.Contains(level, owners.Roles.Single(role => role.Name == "Helper").Levels);
        Assert.Empty(members.Roles.Single(role => role.Name == "Helper").Levels);
    }

    [Fact]
    public async Task Ban_RemovesTheServerAndNamesTheReasonOnlyToThePersonConcerned()
    {
        ulong member = (ulong)_accounts[_member].Value;
        var ban = new BanMemberRequest { AccountId = member, Reason = "Spam" };
        await SucceedAsync(_owner, new Request { BanMember = ban });

        ServerRemoved removed = (await ReceiveAsync(_member, Event.ContentOneofCase.ServerRemoved)).ServerRemoved;
        MemberRemoved gone = (await ReceiveAsync(_owner, Event.ContentOneofCase.MemberRemoved)).MemberRemoved;

        Assert.Equal(("Spam", member), (removed.BanReason, gone.AccountId));
    }

    [Fact]
    public async Task TimeOut_IsExplainedToThePersonConcerned()
    {
        var timeOut = new TimeOutMemberRequest
        {
            AccountId = (ulong)_accounts[_member].Value,
            Seconds = 60,
            Reason = "Calm down",
        };
        await SucceedAsync(_owner, new Request { TimeOutMember = timeOut });

        ServerAccess access = (await ReceiveAsync(_member, Event.ContentOneofCase.AccessChanged)).AccessChanged;

        Assert.Equal("Calm down", access.TimeOutReason);
    }

    [Fact]
    public async Task Deletion_RemovesTheServerForEveryoneExceptItsOwner()
    {
        await SucceedAsync(_owner, new Request { DeleteServer = new DeleteServerRequest() });

        Event owners = await ReceiveAsync(_owner, Event.ContentOneofCase.ServerChanged);
        Event members = await ReceiveAsync(_member, Event.ContentOneofCase.ServerRemoved);

        Assert.NotEqual(0u, owners.ServerChanged.RestorableUntilMs);
        Assert.Equal("", members.ServerRemoved.BanReason);
        NodeHello hello = await SayHelloAgainAsync(_accounts[_member], lastEventId: null);
        Assert.Empty(hello.Servers);
        Assert.Single((await SayHelloAgainAsync(_accounts[_owner], lastEventId: null)).Servers);
    }

    [Fact]
    public async Task Application_IsOnlyAnnouncedToThoseWhoAnswerIt()
    {
        var change = new ChangeServerRequest
        {
            Name = "Tavern",
            DisplayName = "Tavern",
            IsListed = true,
            JoinMode = JoinMode.Application,
        };
        await SucceedAsync(_owner, new Request { ChangeServer = change });
        TestApp applicant = await ConnectAsync("Applicant");
        await SucceedAsync(applicant, new Request { JoinServer = new JoinServerRequest() });
        await ReceiveAsync(_owner, Event.ContentOneofCase.ApplicationsChanged);

        var refuse = new AnswerApplicationRequest { AccountId = (ulong)_accounts[applicant].Value };
        await SucceedAsync(_owner, new Request { AnswerApplication = refuse });
        Event refused = await ReceiveAsync(applicant, Event.ContentOneofCase.ApplicationRefused);
        Assert.Equal(_server, refused.ServerId);

        // Everything that the member has heard until the next change of the channels.
        await SucceedAsync(_owner, CreateChannel("news"));
        Event next;
        do
        {
            next = (await _member.ReceiveAsync(TestEnd)).Event;
            Assert.NotEqual(Event.ContentOneofCase.ApplicationsChanged, next.ContentCase);
        }
        while (next.AccessChanged is null);
    }

    [Fact]
    public async Task Return_BringsWhatHappenedOnTheServerMeanwhile()
    {
        AccountId member = _accounts[_member];
        Session phone = await _test.StartSessionAsync(member, TestEnd);
        NodeHello before = await SayHelloAgainAsync(member, lastEventId: null);
        await SucceedAsync(_owner, CreateChannel("news"));
        await SucceedAsync(_owner, CreateChannel("games"));
        long last = await _test.Accounts.Database.ReadAsync(Node.Events.EventLog.ReadNewest, TestEnd);
        await _test.WaitUntilPassedOnAsync(phone, last, TestEnd);

        TestApp returning = await _test.ConnectAsync(phone, TestEnd);
        NodeHello hello = await returning.SayHelloAsync(TestEnd, (long)before.LastEventId);

        Assert.True(hello.IsResumed);
        Assert.Equal("Tavern", Assert.Single(hello.Servers).Server.Name);
        Event access = await ReceiveAsync(returning, Event.ContentOneofCase.AccessChanged);
        Assert.Equal(["general", "news", "games"], access.AccessChanged.Channels.Select(channel => channel.Name));
    }

    private static Request CreateChannel(string name)
    {
        return new Request { CreateChannel = new CreateChannelRequest { Kind = ChannelKind.Text, Name = name } };
    }

    private async Task<TestApp> ConnectAsync(string username)
    {
        AccountId account = await _test.Accounts.SignUpAsync(username, TestEnd);
        TestApp app = await _test.ConnectAsync(await _test.StartSessionAsync(account, TestEnd), TestEnd);
        await app.SayHelloAsync(TestEnd);
        _accounts.Add(app, account);
        return app;
    }

    private async Task<NodeHello> SayHelloAgainAsync(AccountId account, long? lastEventId)
    {
        Session session = await _test.StartSessionAsync(account, TestEnd);
        TestApp app = await _test.ConnectAsync(session, TestEnd);
        return await app.SayHelloAsync(TestEnd, lastEventId);
    }

    private async Task<LoadedServer> LoadAsync(TestApp app)
    {
        return (await SucceedAsync(app, new Request { LoadServer = new LoadServerRequest() })).LoadedServer;
    }

    /// <summary>Sends a request with a connection of its own, so that no event gets lost while waiting.</summary>
    private async Task<Reply> SucceedAsync(TestApp app, Request request)
    {
        request.ServerId = _server;
        request.ActionId = ByteString.CopyFrom(ActionId.Create().ToByteArray());
        Session session = await _test.Accounts.StartSessionAsync(_accounts[app], TestEnd);
        TestApp own = await _test.ConnectAsync(session, TestEnd);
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
    private static async Task<Event> ReceiveAsync(TestApp app, Event.ContentOneofCase content)
    {
        while (true)
        {
            NodeMessage message = await app.ReceiveAsync(TestEnd).WaitAsync(TimeSpan.FromSeconds(20), TestEnd);
            if (message.Event?.ContentCase == content)
            {
                return message.Event;
            }
        }
    }
}
