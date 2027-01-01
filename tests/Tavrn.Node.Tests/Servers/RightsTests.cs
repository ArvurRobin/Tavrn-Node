using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Servers;

/// <summary>Checks that nobody can get or give more than they have, and that every change counts at once.</summary>
public sealed class RightsTests : IAsyncLifetime
{
    private static readonly PermissionLevel s_managing =
        TestServers.Level(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsChange);

    private static readonly PermissionLevel s_banning =
        TestServers.Level(Permission.ModerateMembers, PermissionLevels.ModerateMembersBan);

    private static readonly PermissionLevel s_reading =
        TestServers.Level(Permission.Messages, PermissionLevels.MessagesRead);

    private static readonly PermissionLevel s_sending =
        TestServers.Level(Permission.Messages, PermissionLevels.MessagesSend);

    private readonly TestServers _test = new();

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
    public async Task Member_CanOnlyManagePeopleBelow()
    {
        AccountId low = await _test.AddMemberAsync("Low", [s_managing, s_banning]);
        ulong lowRole = (await _test.LoadAsync(low)).Access.RoleId;

        // Each new role goes below the ones before, so the next ones are moved up.
        AccountId middle = await _test.AddMemberAsync("Middle", [s_managing, s_banning]);
        AccountId equal = await _test.AddMemberAsync("Equal");
        ulong middleRole = (await _test.LoadAsync(middle)).Access.RoleId;
        await _test.SetRoleAsync(_test.Owner, equal, middleRole);
        await ChangeRoleAsync(_test.Owner, middleRole, rank: 2, s_managing, s_banning);
        AccountId admin = await _test.AddMemberAsync("Admin");
        await _test.SetRoleAsync(_test.Owner, admin, await _test.FindRoleAsync(RoleKind.Admin));

        foreach (AccountId above in new[] { middle, equal, admin, _test.Owner })
        {
            Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(middle, Ban(above)));
            Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(middle, Give(above, lowRole)));
        }

        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(low, Ban(middle)));
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(admin, Ban(_test.Owner)));
        await _test.SucceedAsync(middle, Ban(low));
        await _test.SucceedAsync(admin, Ban(middle));
    }

    [Fact]
    public async Task Member_CanOnlyGiveRolesBelowTheOwn()
    {
        AccountId author = await _test.AddMemberAsync("Author", [s_managing]);
        ulong own = (await _test.LoadAsync(author)).Access.RoleId;
        AccountId other = await _test.AddMemberAsync("Other");

        ulong admin = await _test.FindRoleAsync(RoleKind.Admin);
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, Give(other, admin)));
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, Give(other, own)));
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, Give(author, admin)));
    }

    [Fact]
    public async Task Role_CanOnlyGetLevelsThatItsAuthorHas()
    {
        AccountId author = await _test.AddMemberAsync("Author", [s_managing, s_reading]);
        ulong own = (await _test.LoadAsync(author)).Access.RoleId;

        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, CreateRole("Strong", s_banning)));
        await ChangeRoleAsync(_test.Owner, own, rank: 1, s_managing, s_reading, s_banning);
        ulong created = (await _test.SucceedAsync(author, CreateRole("Strong", s_banning))).CreatedId;

        // What is there already may stay, and can be taken away, but not be given back.
        await ChangeRoleAsync(_test.Owner, own, rank: 2, s_managing, s_reading);
        await ChangeRoleAsync(author, created, rank: 1, s_banning);
        await ChangeRoleAsync(author, created, rank: 1);
        Assert.Equal(ErrorCode.NotAllowed, await FailToChangeRoleAsync(author, created, rank: 1, s_banning));
        Assert.Equal(ErrorCode.NotAllowed, await FailToChangeRoleAsync(author, created, rank: 2));
        Assert.Equal(ErrorCode.NotAllowed, await FailToChangeRoleAsync(author, own, rank: 2));
        Assert.Equal(
            ErrorCode.NotAllowed,
            await FailToChangeRoleAsync(author, await _test.FindRoleAsync(RoleKind.Admin), rank: 2));
    }

    [Fact]
    public async Task Admins_CannotChangeTheAdminRole()
    {
        ulong admin = await _test.FindRoleAsync(RoleKind.Admin);
        ulong user = await _test.FindRoleAsync(RoleKind.User);

        Assert.Equal(ErrorCode.NotAllowed, await FailToChangeRoleAsync(_test.Owner, admin, rank: 1));
        var deleteAdmin = new Request { DeleteRole = new DeleteRoleRequest { RoleId = admin } };
        var deleteUser = new Request { DeleteRole = new DeleteRoleRequest { RoleId = user } };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(_test.Owner, deleteAdmin));
        Assert.Equal(ErrorCode.InvalidRequest, await _test.FailAsync(_test.Owner, deleteUser));

        // The User role can be changed like any other.
        AccountId member = await _test.AddMemberAsync("Member");
        await ChangeRoleAsync(_test.Owner, user, rank: 0, s_reading);
        Assert.Equal(1, (await _test.FindAccessAsync(member))!.Profile.GetLevel(Permission.Messages));
    }

    [Fact]
    public async Task User_WithTheRightToCreateRoles_CannotCreateOneAboveItself()
    {
        ulong user = await _test.FindRoleAsync(RoleKind.User);
        await ChangeRoleAsync(_test.Owner, user, rank: 0, s_managing);
        AccountId member = await _test.AddMemberAsync("Member");

        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(member, CreateRole("Mine")));
    }

    [Fact]
    public async Task Group_CanOnlyGiveWhatItsAuthorHas()
    {
        ulong strong = await _test.CreateGroupAsync("Strong", [s_banning]);
        AccountId author = await _test.AddMemberAsync("Author", [s_managing]);
        AccountId other = await _test.AddMemberAsync("Other");

        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, AddTo(strong, other)));
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, AddTo(strong, author)));
        var create = new CreateGroupRequest { Name = "New", Levels = { s_banning } };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, new Request { CreateGroup = create }));

        // Admins can do everything anyway, so they may be in any group.
        await _test.SucceedAsync(_test.Owner, AddTo(strong, _test.Owner));
    }

    [Fact]
    public async Task Rule_CannotOpenAChannelFurtherThanItsAuthorMayGo()
    {
        AccountId author = await _test.AddMemberAsync("Author", [s_managing, s_sending]);
        ulong role = (await _test.LoadAsync(author)).Access.RoleId;
        AccountId other = await _test.AddMemberAsync("Other");
        ulong group = await _test.CreateGroupAsync("Friends", [], author, other);
        ulong channel = await _test.CreateChannelAsync("news", Rule(role, s_reading));

        // Users can send there, so for them nothing would change. But the author is in the group as well.
        var raise = new ChannelRule { GroupId = group, Levels = { s_sending } };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, SetRule(channel, raise)));
        var lower = new ChannelRule { AccountId = (ulong)other.Value, Levels = { s_reading } };
        await _test.SucceedAsync(author, SetRule(channel, lower));
        Assert.Equal(1, await FindChannelLevelAsync(other, channel));

        PermissionLevel mention = TestServers.Level(Permission.Mentions, PermissionLevels.MentionsEveryone);
        lower.Levels.Add(mention);
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, SetRule(channel, lower)));
    }

    [Fact]
    public async Task Rule_ThatLimitsItsAuthor_CannotBeRemovedByThem()
    {
        AccountId author = await _test.AddMemberAsync("Author", [s_managing, s_sending]);
        ulong group = await _test.CreateGroupAsync("Limited", [], author);
        var limit = new ChannelRule { GroupId = group, Levels = { s_reading } };
        ulong channel = await _test.CreateChannelAsync("news", limit);

        var empty = new ChannelRule { GroupId = group };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, SetRule(channel, empty)));
        var delete = new Request { DeleteGroup = new DeleteGroupRequest { GroupId = group } };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(author, delete));
        Assert.Equal(1, await FindChannelLevelAsync(author, channel));
    }

    [Fact]
    public async Task HiddenChannel_LooksAsIfItDidNotExist()
    {
        ulong user = await _test.FindRoleAsync(RoleKind.User);
        PermissionLevel hidden = TestServers.Level(Permission.Messages, 0);
        PermissionLevel editing = TestServers.Level(Permission.Channels, PermissionLevels.ChannelsCreate);
        AccountId author = await _test.AddMemberAsync("Author", [editing, s_managing, s_sending]);
        ulong role = (await _test.LoadAsync(author)).Access.RoleId;
        ulong channel = await _test.CreateChannelAsync("secret", Rule(user, hidden), Rule(role, hidden));

        Assert.DoesNotContain((await _test.LoadAsync(author)).Access.Channels, one => one.ChannelId == channel);
        Request[] requests =
        [
            new() { ChangeChannel = new ChangeChannelRequest { ChannelId = channel, Name = "x" } },
            new() { DeleteChannel = new DeleteChannelRequest { ChannelId = channel } },
            new() { ListChannelRules = new ListChannelRulesRequest { ChannelId = channel } },
            SetRule(channel, Rule(user)),
        ];
        foreach (Request request in requests)
        {
            Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(author, request));
        }
    }

    [Fact]
    public async Task EveryChange_CountsAtOnce()
    {
        AccountId member = await _test.AddMemberAsync("Member");
        ulong user = await _test.FindRoleAsync(RoleKind.User);
        ulong channel = await _test.CreateChannelAsync("news");
        Assert.Equal(2, await FindChannelLevelAsync(member, channel));

        await _test.SetRuleAsync(channel, Rule(user, s_reading));
        Assert.Equal(1, await FindChannelLevelAsync(member, channel));

        ulong group = await _test.CreateGroupAsync("Writers", [], member);
        await _test.SetRuleAsync(channel, new ChannelRule { GroupId = group, Levels = { s_sending } });
        Assert.Equal(2, await FindChannelLevelAsync(member, channel));

        PermissionLevel nothing = TestServers.Level(Permission.Messages, 0);
        await _test.SetRuleAsync(
            channel,
            new ChannelRule { AccountId = (ulong)member.Value, Levels = { nothing } });
        Assert.Equal(0, await FindChannelLevelAsync(member, channel));

        await _test.SetRuleAsync(channel, new ChannelRule { AccountId = (ulong)member.Value });
        Assert.Equal(2, await FindChannelLevelAsync(member, channel));

        await _test.SucceedAsync(
            _test.Owner,
            new Request { DeleteGroup = new DeleteGroupRequest { GroupId = group } });
        Assert.Equal(1, await FindChannelLevelAsync(member, channel));

        ulong role = await _test.CreateRoleAsync("Writer", [s_sending]);
        await _test.SetRoleAsync(_test.Owner, member, role);
        Assert.Equal(2, await FindChannelLevelAsync(member, channel));

        await _test.SucceedAsync(_test.Owner, new Request { DeleteRole = new DeleteRoleRequest { RoleId = role } });
        Assert.Equal(1, await FindChannelLevelAsync(member, channel));
    }

    [Fact]
    public async Task Check_AskedAgain_ReturnsTheKeptResultAndNeedsNoMemory()
    {
        AccountId member = await _test.AddMemberAsync("Member");
        AccountId equal = await _test.AddMemberAsync("Equal");

        // A change is answered a moment before the check learns that it is saved. Until then, nothing is kept.
        MemberAccess? first = await _test.FindAccessAsync(member);
        while (!ReferenceEquals(first, await _test.FindAccessAsync(member)))
        {
            TestEnd.ThrowIfCancellationRequested();
            first = await _test.FindAccessAsync(member);
        }

        // People with the same rights share them.
        Assert.Same(first!.Profile, (await _test.FindAccessAsync(equal))!.Profile);

        long allocated = await _test.Accounts.Database.ReadAsync(
            connection =>
            {
                var server = new Node.Servers.ServerNumber(1);
                _test.Accounts.Permissions.Find(connection, server, member);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++)
                {
                    _test.Accounts.Permissions.Find(connection, server, member);
                }

                return GC.GetAllocatedBytesForCurrentThread() - before;
            },
            TestEnd);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public async Task ChangeThatFails_LeavesTheRightsAsTheyWere()
    {
        AccountId member = await _test.AddMemberAsync("Member");
        var server = new Node.Servers.ServerNumber(1);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await _test.Accounts.Database.WriteAsync<int>(
            connection =>
            {
                ChangeUserLevel(connection, 1);
                _test.Accounts.Permissions.MarkChanged(connection, server);
                Assert.Equal(1, FindLevel(connection));
                throw new InvalidOperationException("Something went wrong afterwards.");
            },
            TestEnd));
        Assert.Equal(2, await _test.Accounts.Database.ReadAsync(FindLevel, TestEnd));

        await _test.Accounts.Database.WriteAsync(
            connection =>
            {
                ChangeUserLevel(connection, 0);
                _test.Accounts.Permissions.MarkChanged(connection, server);
                return true;
            },
            TestEnd);
        Assert.Equal(0, await _test.Accounts.Database.ReadAsync(FindLevel, TestEnd));

        int FindLevel(SqliteConnection connection)
        {
            return _test.Accounts.Permissions.Find(connection, server, member)!.Profile.GetLevel(Permission.Messages);
        }

        static void ChangeUserLevel(SqliteConnection connection, int level)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"UPDATE role_levels SET level = {level} WHERE permission = 1";
            command.ExecuteNonQuery();
        }
    }

    [Fact]
    public async Task ManyMembers_AreForgottenFromTimeToTimeButStillFound()
    {
        // The Node keeps what 20,000 members may do.
        const int FirstId = 2_000_000;
        const int Count = 20_050;
        string numbers =
            $"WITH RECURSIVE ids (id) AS (SELECT {FirstId} UNION ALL SELECT id + 1 FROM ids LIMIT {Count})";
        await _test.Accounts.RunAsync(
            "INSERT INTO accounts (account_id, username, is_node_admin, created_at) "
                + $"{numbers} SELECT id, 'user' || id, 0, 0 FROM ids",
            TestEnd);
        await _test.Accounts.RunAsync(
            "INSERT INTO server_members (server_number, account_id, role_id) "
                + $"{numbers} SELECT 1, id, {await _test.FindRoleAsync(RoleKind.User)} FROM ids",
            TestEnd);

        int found = await _test.Accounts.Database.ReadAsync(
            connection => Enumerable.Range(FirstId, Count).Count(id =>
                _test.Accounts.Permissions.Find(
                    connection,
                    new Node.Servers.ServerNumber(1),
                    new AccountId(id)) is not null),
            TestEnd);

        Assert.Equal(Count, found);
    }

    private static ChannelRule Rule(ulong role, params PermissionLevel[] levels)
    {
        return new ChannelRule { RoleId = role, Levels = { levels } };
    }

    private static Request SetRule(ulong channel, ChannelRule rule)
    {
        return new Request { SetChannelRule = new SetChannelRuleRequest { ChannelId = channel, Rule = rule } };
    }

    private static Request Ban(AccountId member)
    {
        return new Request { BanMember = new BanMemberRequest { AccountId = (ulong)member.Value, Reason = "x" } };
    }

    private static Request Give(AccountId member, ulong role)
    {
        return new Request
        {
            SetMemberRole = new SetMemberRoleRequest { AccountId = (ulong)member.Value, RoleId = role },
        };
    }

    private static Request AddTo(ulong group, AccountId member)
    {
        return new Request
        {
            SetGroupMember = new SetGroupMemberRequest
            {
                GroupId = group,
                AccountId = (ulong)member.Value,
                IsMember = true,
            },
        };
    }

    private static Request CreateRole(string name, params PermissionLevel[] levels)
    {
        return new Request { CreateRole = new CreateRoleRequest { Name = name, Levels = { levels } } };
    }

    private static Request ChangeRole(ulong role, uint rank, PermissionLevel[] levels)
    {
        var change = new ChangeRoleRequest { RoleId = role, Name = $"Role {role}", Rank = rank, Levels = { levels } };
        return new Request { ChangeRole = change };
    }

    private async Task ChangeRoleAsync(AccountId author, ulong role, uint rank, params PermissionLevel[] levels)
    {
        await _test.SucceedAsync(author, ChangeRole(role, rank, levels));
    }

    private async Task<ErrorCode> FailToChangeRoleAsync(
        AccountId author,
        ulong role,
        uint rank,
        params PermissionLevel[] levels)
    {
        return await _test.FailAsync(author, ChangeRole(role, rank, levels));
    }

    private async Task<int> FindChannelLevelAsync(AccountId account, ulong channel)
    {
        MemberAccess? access = await _test.FindAccessAsync(account);
        return access!.Profile.GetChannelLevels((long)channel)[(int)Permission.Messages];
    }
}
