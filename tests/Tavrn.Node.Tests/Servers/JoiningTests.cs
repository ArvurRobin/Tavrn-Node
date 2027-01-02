using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Servers;

public sealed class JoiningTests : IAsyncLifetime
{
    private readonly TestServers _test = new();
    private AccountId _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task OpenServer_LetsEveryoneInWithTheUserRole()
    {
        JoinResult joined = (await _test.SucceedAsync(_anna, Join())).JoinResult;

        Assert.Equal((_test.Tavern, false), (joined.ServerId, joined.IsWaiting));
        LoadedServer loaded = await _test.LoadAsync(_anna);
        Assert.Equal(await _test.FindRoleAsync(RoleKind.User), loaded.Access.RoleId);
        Assert.Equal("general", Assert.Single(loaded.Access.Channels).Name);
        Assert.Equal(ErrorCode.AlreadyMember, await _test.FailAsync(_anna, Join()));
    }

    [Fact]
    public async Task KnownMembers_FollowEveryoneWhoJoinsAndLeaves()
    {
        Assert.Equal([_test.Owner], await ListMembersAsync());

        await _test.SucceedAsync(_anna, Join());
        Assert.Equivalent(new[] { _test.Owner, _anna }, await ListMembersAsync(), strict: true);
        Assert.Equivalent(new[] { _test.Owner, _anna }, await ListMembersAsync(), strict: true);

        await _test.SucceedAsync(_anna, new Request { LeaveServer = new LeaveServerRequest() });
        Assert.Equal([_test.Owner], await ListMembersAsync());
    }

    [Fact]
    public async Task Rules_MustBeAccepted()
    {
        await _test.SetJoinModeAsync(JoinMode.Open, rules: "Be kind.");

        var preview = new Request { PreviewServer = new PreviewServerRequest() };
        Assert.Equal("Be kind.", (await _test.SucceedAsync(_anna, preview)).ServerPreview.Rules);
        Assert.Equal(ErrorCode.RulesNotAccepted, await _test.FailAsync(_anna, Join()));
        await _test.SucceedAsync(_anna, Join(acceptsRules: true));
    }

    [Fact]
    public async Task HiddenServer_CannotBeFoundWithoutAnInvitation()
    {
        string code = (await CreateInviteAsync()).Code;
        await _test.SetJoinModeAsync(JoinMode.Invite, isListed: false);

        Assert.Empty(await ListAsync(_anna));
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, Join()));
        var preview = new Request { PreviewServer = new PreviewServerRequest() };
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, preview));

        preview.PreviewServer.InviteCode = code;
        preview.ServerId = ByteString.CopyFrom(new byte[16]);
        Assert.Equal("Tavern", (await _test.SucceedAsync(_anna, preview)).ServerPreview.Server.Server.Name);
        await _test.SucceedAsync(_anna, Join(code));
        Assert.NotNull(await _test.FindAccessAsync(_anna));
    }

    [Fact]
    public async Task ListedServer_ThatNeedsAnInvitation_ShowsItselfButLetsNobodyIn()
    {
        await _test.SetJoinModeAsync(JoinMode.Invite);

        ListedServer listed = Assert.Single(await ListAsync(_anna));
        Assert.Equal((1u, false, false), (listed.MemberCount, listed.IsMember, listed.HasApplied));
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(_anna, Join()));
    }

    [Theory]
    [InlineData(JoinMode.Open)]
    [InlineData(JoinMode.Application)]
    public async Task HiddenServer_MustWorkWithInvitations(JoinMode mode)
    {
        var request = new ChangeServerRequest { Name = "Tavern", DisplayName = "Tavern", JoinMode = mode };

        Assert.Equal(
            ErrorCode.InvalidRequest,
            await _test.FailAsync(_test.Owner, new Request { ChangeServer = request }));
    }

    [Fact]
    public async Task Invitation_WorksAsOftenAsItSays()
    {
        string code = (await CreateInviteAsync(mostUses: 1)).Code;
        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);

        await _test.SucceedAsync(_anna, Join(code));

        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(bert, Join(code)));
        Assert.Empty(await ListInvitesAsync(_test.Owner));
    }

    [Fact]
    public async Task Invitation_ExpiresAndCanBeCancelled()
    {
        CreatedInvite first = await CreateInviteAsync();
        CreatedInvite second = await CreateInviteAsync();
        var cancel = new CancelInviteRequest { InviteId = first.InviteId };
        await _test.SucceedAsync(_test.Owner, new Request { CancelInvite = cancel });

        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, Join(first.Code)));
        Assert.Equal(second.InviteId, Assert.Single(await ListInvitesAsync(_test.Owner)).InviteId);

        _test.Accounts.Clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, Join(second.Code)));
        Assert.Empty(await ListInvitesAsync(_test.Owner));
    }

    [Fact]
    public async Task Invitation_AskedForAgain_ReplacesTheCodeThatNeverArrived()
    {
        var request = new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } };
        string lost = (await _test.SucceedAsync(_test.Owner, request)).CreatedInvite.Code;
        string code = (await _test.SucceedAsync(_test.Owner, request)).CreatedInvite.Code;

        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, Join(lost)));
        await _test.SucceedAsync(_anna, Join(code));
    }

    [Fact]
    public async Task Inviter_SeesOnlyOwnInvitations()
    {
        await CreateInviteAsync();
        AccountId inviter = await _test.AddMemberAsync(
            "Inviter",
            [TestServers.Level(Permission.AddingMembers, PermissionLevels.AddingMembersInvite)]);
        var create = new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } };
        ulong own = (await _test.SucceedAsync(inviter, create)).CreatedInvite.InviteId;

        Assert.Equal(own, Assert.Single(await ListInvitesAsync(inviter)).InviteId);
        Assert.Equal(2, (await ListInvitesAsync(_test.Owner)).Count);
    }

    [Fact]
    public async Task Application_WaitsUntilItIsApproved()
    {
        await _test.SetJoinModeAsync(JoinMode.Application);
        Request join = Join();
        join.JoinServer.Message = " Hello! ";

        Assert.True((await _test.SucceedAsync(_anna, join)).JoinResult.IsWaiting);
        Assert.Null(await _test.FindAccessAsync(_anna));
        Assert.True(Assert.Single(await ListAsync(_anna)).HasApplied);
        Application application = Assert.Single(await ListApplicationsAsync());
        Assert.Equal(((ulong)_anna.Value, "Anna", "Hello!"),
            (application.AccountId, application.Username, application.Message));

        await AnswerAsync(isApproved: true);

        Assert.NotNull(await _test.FindAccessAsync(_anna));
        Assert.Empty(await ListApplicationsAsync());
        // The app that asks again, because the first answer got lost, learns how it is now.
        Assert.False((await _test.SucceedAsync(_anna, join)).JoinResult.IsWaiting);
    }

    [Fact]
    public async Task Application_ThatIsRefused_CanBeSentAgain()
    {
        await _test.SetJoinModeAsync(JoinMode.Application);
        await _test.SucceedAsync(_anna, Join());
        await AnswerAsync(isApproved: false);

        Assert.Null(await _test.FindAccessAsync(_anna));
        Assert.True((await _test.SucceedAsync(_anna, Join())).JoinResult.IsWaiting);
        await _test.SucceedAsync(_anna, Join());
        Assert.Single(await ListApplicationsAsync());
    }

    [Fact]
    public async Task Invitation_AlsoLetsPeopleInWhoHaveApplied()
    {
        await _test.SetJoinModeAsync(JoinMode.Application);
        await _test.SucceedAsync(_anna, Join());

        await _test.SucceedAsync(_anna, Join((await CreateInviteAsync()).Code));

        Assert.NotNull(await _test.FindAccessAsync(_anna));
        Assert.Empty(await ListApplicationsAsync());
    }

    [Fact]
    public async Task Ban_KeepsPeopleOutEvenWithAnInvitationUntilItIsLifted()
    {
        await _test.SucceedAsync(_anna, Join());
        ulong anna = (ulong)_anna.Value;
        var ban = new BanMemberRequest { AccountId = anna, Reason = "Spam" };
        Assert.Equal(
            ErrorCode.InvalidReason,
            await _test.FailAsync(
                _test.Owner,
                new Request { BanMember = new BanMemberRequest { AccountId = anna, Reason = " " } }));
        await _test.SucceedAsync(_test.Owner, new Request { BanMember = ban });

        Assert.Null(await _test.FindAccessAsync(_anna));
        string code = (await CreateInviteAsync()).Code;
        Assert.Equal(ErrorCode.Banned, await _test.FailAsync(_anna, Join(code)));
        var preview = new Request { PreviewServer = new PreviewServerRequest() };
        Assert.Equal("Spam", (await _test.SucceedAsync(_anna, preview)).ServerPreview.BanReason);
        var list = new Request { ListBans = new ListBansRequest() };
        Assert.Equal(("Anna", "Spam"), (await _test.SucceedAsync(_test.Owner, list)).BanList.Bans
            .Select(one => (one.Username, one.Reason)).Single());

        await _test.SucceedAsync(_test.Owner, new Request { LiftBan = new LiftBanRequest { AccountId = anna } });
        await _test.SucceedAsync(_anna, Join());
    }

    [Fact]
    public async Task Ban_OfSomeoneWhoWasNeverHere_IsNotFound()
    {
        var ban = new BanMemberRequest { AccountId = (ulong)_anna.Value, Reason = "x" };

        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_test.Owner, new Request { BanMember = ban }));
    }

    [Fact]
    public async Task Leaving_TakesRoleGroupsAndInvitationsAway()
    {
        PermissionLevel[] inviting =
            [TestServers.Level(Permission.AddingMembers, PermissionLevels.AddingMembersInvite)];
        AccountId bert = await _test.AddMemberAsync("Bert", inviting);
        ulong group = await _test.CreateGroupAsync("Friends", [], bert);
        ulong channel = await _test.FindFirstChannelAsync();
        await _test.SetRuleAsync(channel, new ChannelRule
        {
            AccountId = (ulong)bert.Value,
            Levels = { TestServers.Level(Permission.Messages, 1) },
        });
        await _test.SucceedAsync(bert, new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } });

        var leave = new Request { LeaveServer = new LeaveServerRequest() };
        await _test.SucceedAsync(bert, leave);
        await _test.SucceedAsync(bert, leave);

        Assert.Null(await _test.FindAccessAsync(bert));
        Assert.Empty(await ListInvitesAsync(_test.Owner));
        await _test.SucceedAsync(bert, Join());
        LoadedServer loaded = await _test.LoadAsync(bert);
        Assert.Equal(await _test.FindRoleAsync(RoleKind.User), loaded.Access.RoleId);
        Assert.Equal(2u, Assert.Single(loaded.Access.Channels).Levels
            .Single(level => level.Permission == Permission.Messages).Level);
        var members = new Request { ListMembers = new ListMembersRequest() };
        Assert.DoesNotContain(
            (await _test.SucceedAsync(_test.Owner, members)).MemberList.Members,
            member => member.GroupIds.Contains(group));
    }

    [Fact]
    public async Task Owner_CannotLeave()
    {
        var leave = new Request { LeaveServer = new LeaveServerRequest() };

        Assert.Equal(ErrorCode.IsOwner, await _test.FailAsync(_test.Owner, leave));
    }

    [Fact]
    public async Task TimeOut_SurvivesLeavingAndEndsByItself()
    {
        await _test.SucceedAsync(_anna, Join());
        var timeOut = new TimeOutMemberRequest { AccountId = (ulong)_anna.Value, Seconds = 60, Reason = "Calm down" };
        await _test.SucceedAsync(_test.Owner, new Request { TimeOutMember = timeOut });
        await _test.SucceedAsync(_anna, new Request { LeaveServer = new LeaveServerRequest() });
        await _test.SucceedAsync(_anna, Join());

        DateTimeOffset now = _test.Accounts.Clock.Now;
        ServerAccess access = (await _test.LoadAsync(_anna)).Access;
        Assert.Equal("Calm down", access.TimeOutReason);
        Assert.Equal((ulong)now.AddSeconds(60).ToUnixTimeMilliseconds(), access.TimedOutUntilMs);
        Assert.False((await _test.FindAccessAsync(_anna))!.Can(Permission.Messages, 2, now));
        Assert.True((await _test.FindAccessAsync(_anna))!.Can(Permission.Messages, 2, now.AddSeconds(60)));
    }

    [Theory]
    [InlineData(ErrorCode.Unspecified, 99)]
    [InlineData(ErrorCode.TooMany, 100)]
    public async Task Account_CanBeOnAtMostOneHundredServers(ErrorCode expected, int joined)
    {
        for (int i = 0; i < joined; i++)
        {
            await _test.CreateServerAsync(_anna, $"Server{i}");
        }

        Assert.Equal(expected, (await _test.AskAsync(_anna, Join())).Error);
    }

    [Fact]
    public async Task ActionId_OfSomethingElse_DoesNotLeadToTheServerOfSomeoneElse()
    {
        // The outcome of an earlier action, which is the same number as the one of the Server.
        var action = ActionId.Create();
        await _test.Accounts.Database.WriteAsync(
            connection =>
            {
                Node.Events.HandledActions.Add(connection, _anna, action, outcome: 1, _test.Accounts.Clock.Now);
                return true;
            },
            TestEnd);
        var create = new Request { CreateServer = new CreateServerRequest { Name = "Inn", DisplayName = "Inn" } };
        create.ActionId = ByteString.CopyFrom(action.ToByteArray());
        Request join = Join();
        join.ActionId = create.ActionId;

        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, create));
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_anna, join));
    }

    [Fact]
    public async Task CleanUp_RemovesWhatIsOver()
    {
        await CreateInviteAsync();
        await _test.SucceedAsync(_anna, Join());
        var timeOut = new TimeOutMemberRequest { AccountId = (ulong)_anna.Value, Seconds = 60, Reason = "x" };
        await _test.SucceedAsync(_test.Owner, new Request { TimeOutMember = timeOut });
        await _test.SetJoinModeAsync(JoinMode.Application);
        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);
        await _test.SucceedAsync(bert, Join());
        const string CountSql = """
            SELECT (SELECT COUNT(*) FROM server_invites) || ' ' || (SELECT COUNT(*) FROM server_time_outs) || ' '
                || (SELECT COUNT(*) FROM server_applications) || ' ' || (SELECT COUNT(*) > 0 FROM action_log)
            """;

        await CleanUpAfterAsync(TimeSpan.Zero);
        Assert.Equal("1 1 1 1", await _test.Accounts.ReadAsync(CountSql, TestEnd));
        await CleanUpAfterAsync(TimeSpan.FromHours(2));
        Assert.Equal("0 0 1 1", await _test.Accounts.ReadAsync(CountSql, TestEnd));
        await CleanUpAfterAsync(TimeSpan.FromDays(30));
        Assert.Equal("0 0 0 1", await _test.Accounts.ReadAsync(CountSql, TestEnd));
        await CleanUpAfterAsync(TimeSpan.FromDays(336));
        Assert.Equal("0 0 0 0", await _test.Accounts.ReadAsync(CountSql, TestEnd));
    }

    private static Request Join(string code = "", bool acceptsRules = false)
    {
        return new Request { JoinServer = new JoinServerRequest { InviteCode = code, AcceptsRules = acceptsRules } };
    }

    private async Task CleanUpAfterAsync(TimeSpan time)
    {
        _test.Accounts.Clock.Now += time;
        await _test.Accounts.Database.WriteAsync(
            connection => ServerCleaner.RemoveOld(connection, _test.Accounts.Clock.Now),
            TestEnd);
    }

    private async Task<CreatedInvite> CreateInviteAsync(uint mostUses = 0)
    {
        var create = new CreateInviteRequest { ValidHours = 1, MostUses = mostUses };
        return (await _test.SucceedAsync(_test.Owner, new Request { CreateInvite = create })).CreatedInvite;
    }

    private async Task<IReadOnlyList<Invite>> ListInvitesAsync(AccountId account)
    {
        var request = new Request { ListInvites = new ListInvitesRequest() };
        return (await _test.SucceedAsync(account, request)).InviteList.Invites;
    }

    private async Task<IReadOnlyList<ListedServer>> ListAsync(AccountId account)
    {
        var request = new Request { ListServers = new ListServersRequest() };
        return (await _test.SucceedAsync(account, request)).ServerList.Servers;
    }

    private async Task<IReadOnlyList<Application>> ListApplicationsAsync()
    {
        var request = new Request { ListApplications = new ListApplicationsRequest() };
        return (await _test.SucceedAsync(_test.Owner, request)).ApplicationList.Applications;
    }

    private async Task AnswerAsync(bool isApproved)
    {
        var answer = new AnswerApplicationRequest { AccountId = (ulong)_anna.Value, IsApproved = isApproved };
        await _test.SucceedAsync(_test.Owner, new Request { AnswerApplication = answer });
    }

    private async Task<IReadOnlyCollection<AccountId>> ListMembersAsync()
    {
        ServerId.TryRead(_test.Tavern.Span, out ServerId id);
        return await _test.Accounts.Database.ReadAsync(
            connection => _test.Accounts.Permissions.ListMembers(
                connection,
                ServerStore.Find(connection, id)!.Number),
            TestEnd);
    }
}
