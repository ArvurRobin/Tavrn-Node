using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>Checks which members hear of a change on their Server, and what each of them is told.</summary>
public sealed class ServerEventTests : IAsyncLifetime
{
    private readonly TestLiveServer _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Joining_TellsTheOtherMembers()
    {
        Member joined =
            (await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.MemberChanged)).MemberChanged;

        Assert.Equal("Member", joined.Username);
    }

    [Fact]
    public async Task NewChannel_AppearsAtOnceForThoseWhoSeeIt()
    {
        ulong user = (await _test.LoadAsync(_test.Owner)).Roles.Roles.Single(role => role.Kind == RoleKind.User).RoleId;
        var hidden = new PermissionLevel { Permission = Permission.Messages };
        var create = new CreateChannelRequest
        {
            Kind = ChannelKind.Text,
            Name = "secret",
            Rules = { new ChannelRule { RoleId = user, Levels = { hidden } } },
        };
        await _test.SucceedAsync(_test.Owner, new Request { CreateChannel = create });

        ServerAccess owners =
            (await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.AccessChanged)).AccessChanged;
        Event members = await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.AccessChanged);

        Assert.Equal(["general", "secret"], owners.Channels.Select(channel => channel.Name));
        Assert.Equal(_test.Id, members.ServerId);
        Assert.Equal(["general"], members.AccessChanged.Channels.Select(channel => channel.Name));
    }

    [Fact]
    public async Task ChangeElsewhere_IsNotHeard()
    {
        TestApp stranger = await _test.ConnectAsync("Stranger");
        await _test.SucceedAsync(_test.Owner, CreateChannel("news"));
        await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.AccessChanged);

        // The next thing that the stranger hears is about their own Server.
        await _test.Gateway.Accounts.CreateServerAsync(_test.GetAccount(stranger), "Inn", TestEnd);
        NodeMessage next = await stranger.ReceiveAsync(TestEnd);
        Assert.Equal("Inn", next.Event.ServerChanged.Server.Name);
    }

    [Fact]
    public async Task Roles_AreShownWithTheirLevelsOnlyToThoseWhoMayAssignThem()
    {
        var level = new PermissionLevel { Permission = Permission.Messages, Level = 1 };
        var create = new CreateRoleRequest { Name = "Helper", Levels = { level } };
        await _test.SucceedAsync(_test.Owner, new Request { CreateRole = create });

        RoleList owners =
            (await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.RolesChanged)).RolesChanged;
        RoleList members =
            (await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.RolesChanged)).RolesChanged;

        Assert.Contains(level, owners.Roles.Single(role => role.Name == "Helper").Levels);
        Assert.Empty(members.Roles.Single(role => role.Name == "Helper").Levels);
    }

    [Fact]
    public async Task Ban_RemovesTheServerAndNamesTheReasonOnlyToThePersonConcerned()
    {
        ulong member = (ulong)_test.GetAccount(_test.Member).Value;
        var ban = new BanMemberRequest { AccountId = member, Reason = "Spam" };
        await _test.SucceedAsync(_test.Owner, new Request { BanMember = ban });

        ServerRemoved removed =
            (await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.ServerRemoved)).ServerRemoved;
        MemberRemoved gone =
            (await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.MemberRemoved)).MemberRemoved;

        Assert.Equal(("Spam", member), (removed.BanReason, gone.AccountId));
    }

    [Fact]
    public async Task TimeOut_IsExplainedToThePersonConcerned()
    {
        var timeOut = new TimeOutMemberRequest
        {
            AccountId = (ulong)_test.GetAccount(_test.Member).Value,
            Seconds = 60,
            Reason = "Calm down",
        };
        await _test.SucceedAsync(_test.Owner, new Request { TimeOutMember = timeOut });

        ServerAccess access =
            (await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.AccessChanged)).AccessChanged;

        Assert.Equal("Calm down", access.TimeOutReason);
    }

    [Fact]
    public async Task Deletion_RemovesTheServerForEveryoneExceptItsOwner()
    {
        await _test.SucceedAsync(_test.Owner, new Request { DeleteServer = new DeleteServerRequest() });

        Event owners = await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.ServerChanged);
        Event members = await TestLiveServer.ReceiveAsync(_test.Member, Event.ContentOneofCase.ServerRemoved);

        Assert.NotEqual(0u, owners.ServerChanged.RestorableUntilMs);
        Assert.Equal("", members.ServerRemoved.BanReason);
        NodeHello hello = await SayHelloAgainAsync(_test.GetAccount(_test.Member), lastEventId: null);
        Assert.Empty(hello.Servers);
        Assert.Single((await SayHelloAgainAsync(_test.GetAccount(_test.Owner), lastEventId: null)).Servers);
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
        await _test.SucceedAsync(_test.Owner, new Request { ChangeServer = change });
        TestApp applicant = await _test.ConnectAsync("Applicant");
        await _test.SucceedAsync(applicant, new Request { JoinServer = new JoinServerRequest() });
        await TestLiveServer.ReceiveAsync(_test.Owner, Event.ContentOneofCase.ApplicationsChanged);

        var refuse = new AnswerApplicationRequest { AccountId = (ulong)_test.GetAccount(applicant).Value };
        await _test.SucceedAsync(_test.Owner, new Request { AnswerApplication = refuse });
        Event refused = await TestLiveServer.ReceiveAsync(applicant, Event.ContentOneofCase.ApplicationRefused);
        Assert.Equal(_test.Id, refused.ServerId);

        // Everything that the member has heard until the next change of the channels.
        await _test.SucceedAsync(_test.Owner, CreateChannel("news"));
        Event next;
        do
        {
            next = (await _test.Member.ReceiveAsync(TestEnd)).Event;
            Assert.NotEqual(Event.ContentOneofCase.ApplicationsChanged, next.ContentCase);
        }
        while (next.AccessChanged is null);
    }

    [Fact]
    public async Task Return_BringsWhatHappenedOnTheServerMeanwhile()
    {
        AccountId member = _test.GetAccount(_test.Member);
        Session phone = await _test.Gateway.StartSessionAsync(member, TestEnd);
        NodeHello before = await SayHelloAgainAsync(member, lastEventId: null);
        await _test.SucceedAsync(_test.Owner, CreateChannel("news"));
        await _test.SucceedAsync(_test.Owner, CreateChannel("games"));
        long last = await _test.Gateway.Accounts.Database.ReadAsync(Node.Events.EventLog.ReadNewest, TestEnd);
        await _test.Gateway.WaitUntilPassedOnAsync(phone, last, TestEnd);

        TestApp returning = await _test.Gateway.ConnectAsync(phone, TestEnd);
        NodeHello hello = await returning.SayHelloAsync(TestEnd, (long)before.LastEventId);

        Assert.True(hello.IsResumed);
        Assert.Equal("Tavern", Assert.Single(hello.Servers).Server.Name);
        Event access = await TestLiveServer.ReceiveAsync(returning, Event.ContentOneofCase.AccessChanged);
        Assert.Equal(["general", "news", "games"], access.AccessChanged.Channels.Select(channel => channel.Name));
    }

    private static Request CreateChannel(string name)
    {
        return new Request { CreateChannel = new CreateChannelRequest { Kind = ChannelKind.Text, Name = name } };
    }

    private async Task<NodeHello> SayHelloAgainAsync(AccountId account, long? lastEventId)
    {
        Session session = await _test.Gateway.StartSessionAsync(account, TestEnd);
        TestApp app = await _test.Gateway.ConnectAsync(session, TestEnd);
        return await app.SayHelloAsync(TestEnd, lastEventId);
    }
}
