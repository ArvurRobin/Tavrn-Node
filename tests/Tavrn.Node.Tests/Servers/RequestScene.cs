using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Content = Tavrn.Protocol.Messages.Request.ContentOneofCase;

namespace Tavrn.Node.Tests.Servers;

/// <summary>
/// A Server with one of everything that requests can name, and a valid request of every kind about it. New kinds of
/// requests must be added here, otherwise the tests that go through all of them fail.
/// </summary>
internal sealed class RequestScene
{
    private readonly TestServers _test;
    private readonly ByteString _server;
    private readonly AccountId _owner;

    public RequestScene(TestServers test, ByteString server, AccountId owner)
    {
        _test = test;
        _server = server;
        _owner = owner;
    }

    public AccountId Member { get; private set; }

    /// <summary>What a request needs beside being a member, and nothing if every member may do it.</summary>
    public static (Permission Permission, int Level)? FindNeeded(Content content)
    {
        return content switch
        {
            Content.LoadServer or Content.LeaveServer or Content.ListMembers => null,

            // Only the Owner can do these, whatever else someone may do.
            Content.DeleteServer or Content.RestoreServer or Content.HandOverServer => null,

            Content.ReadSettings => (Permission.ServerSettings, PermissionLevels.ServerSettingsView),
            Content.ChangeServer or Content.ChangeSetting =>
                (Permission.ServerSettings, PermissionLevels.ServerSettingsChange),
            Content.ReadActionLog => (Permission.ActionLog, PermissionLevels.ActionLogView),

            Content.CreateInvite or Content.ListInvites or Content.CancelInvite =>
                (Permission.AddingMembers, PermissionLevels.AddingMembersInvite),
            Content.ListApplications or Content.AnswerApplication =>
                (Permission.AddingMembers, PermissionLevels.AddingMembersApprove),

            Content.ChangeChannel or Content.ChangeCategory => (Permission.Channels, PermissionLevels.ChannelsEdit),
            Content.CreateChannel or Content.DeleteChannel or Content.CreateCategory or Content.DeleteCategory =>
                (Permission.Channels, PermissionLevels.ChannelsCreate),

            Content.ListChannelRules or Content.SetMemberRole or Content.SetGroupMember =>
                (Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsAssign),
            Content.SetChannelRule
                or Content.CreateRole or Content.ChangeRole or Content.DeleteRole
                or Content.CreateGroup or Content.ChangeGroup or Content.DeleteGroup =>
                (Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsChange),

            Content.TimeOutMember => (Permission.ModerateMembers, PermissionLevels.ModerateMembersTimeOut),
            Content.RemoveMember => (Permission.ModerateMembers, PermissionLevels.ModerateMembersRemove),
            Content.BanMember or Content.LiftBan or Content.ListBans =>
                (Permission.ModerateMembers, PermissionLevels.ModerateMembersBan),

            _ => throw new ArgumentOutOfRangeException(nameof(content), content, "Say here what it needs."),
        };
    }

    /// <summary>Fills the Server. The accounts get names that begin with the prefix.</summary>
    public async Task<Dictionary<Content, Request>> CreateAsync(string prefix, CancellationToken cancellationToken)
    {
        Member = await SignUpAsync(prefix + "-member", cancellationToken);
        AccountId applicant = await SignUpAsync(prefix + "-applicant", cancellationToken);
        AccountId banned = await SignUpAsync(prefix + "-banned", cancellationToken);
        await JoinAsync(Member);
        await JoinAsync(banned);
        ulong member = (ulong)Member.Value;
        var ban = new BanMemberRequest { AccountId = (ulong)banned.Value, Reason = "x" };
        await DoAsync(new Request { BanMember = ban });
        string name = prefix + "-server";
        var server = new ChangeServerRequest { Name = name, DisplayName = name, IsListed = true };
        server.JoinMode = JoinMode.Application;
        await DoAsync(new Request { ChangeServer = server });
        await JoinAsync(applicant);

        ulong category = (await DoAsync(Category(name: "first"))).CreatedId;
        ulong channel = (await DoAsync(Channel(name: "first"))).CreatedId;
        ulong role = (await DoAsync(new Request { CreateRole = new CreateRoleRequest { Name = "first" } })).CreatedId;
        var createGroup = new Request { CreateGroup = new CreateGroupRequest { Name = "first" } };
        ulong group = (await DoAsync(createGroup)).CreatedId;
        var invite = new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } };
        ulong inviteId = (await DoAsync(invite)).CreatedInvite.InviteId;

        // Without levels, a rule gives nothing, so the author needs no other permission for it.
        var rule = new ChannelRule { AccountId = member };
        Request[] requests =
        [
            new Request { LoadServer = new LoadServerRequest() },
            new Request { LeaveServer = new LeaveServerRequest() },
            new Request { ChangeServer = server },
            new Request { DeleteServer = new DeleteServerRequest() },
            new Request { RestoreServer = new RestoreServerRequest() },
            new Request { HandOverServer = new HandOverServerRequest { NewOwnerId = member } },
            new Request { ReadSettings = new ReadSettingsRequest() },
            new Request
            {
                ChangeSetting = new ChangeSettingRequest { Setting = ServerSetting.FileMegabytes, Value = 1 },
            },
            new Request { ReadActionLog = new ReadActionLogRequest() },

            new Request { CreateInvite = new CreateInviteRequest { ValidHours = 1 } },
            new Request { ListInvites = new ListInvitesRequest() },
            new Request { CancelInvite = new CancelInviteRequest { InviteId = inviteId } },
            new Request { ListApplications = new ListApplicationsRequest() },
            new Request { AnswerApplication = new AnswerApplicationRequest { AccountId = (ulong)applicant.Value } },

            Channel(name: "second"),
            new Request { ChangeChannel = new ChangeChannelRequest { ChannelId = channel, Name = "new" } },
            new Request { DeleteChannel = new DeleteChannelRequest { ChannelId = channel } },
            Category(name: "second"),
            new Request { ChangeCategory = new ChangeCategoryRequest { CategoryId = category, Name = "new" } },
            new Request { DeleteCategory = new DeleteCategoryRequest { CategoryId = category } },
            new Request { ListChannelRules = new ListChannelRulesRequest { ChannelId = channel } },
            new Request { SetChannelRule = new SetChannelRuleRequest { ChannelId = channel, Rule = rule } },

            new Request { CreateRole = new CreateRoleRequest { Name = "second" } },
            new Request { ChangeRole = new ChangeRoleRequest { RoleId = role, Name = "new", Rank = 1 } },
            new Request { DeleteRole = new DeleteRoleRequest { RoleId = role } },
            new Request { CreateGroup = new CreateGroupRequest { Name = "second" } },
            new Request { ChangeGroup = new ChangeGroupRequest { GroupId = group, Name = "new" } },
            new Request { DeleteGroup = new DeleteGroupRequest { GroupId = group } },

            new Request { ListMembers = new ListMembersRequest() },
            new Request { SetMemberRole = new SetMemberRoleRequest { AccountId = member, RoleId = role } },
            new Request
            {
                SetGroupMember = new SetGroupMemberRequest { AccountId = member, GroupId = group, IsMember = true },
            },
            new Request { RemoveMember = new RemoveMemberRequest { AccountId = member } },
            new Request { TimeOutMember = new TimeOutMemberRequest { AccountId = member, Seconds = 60, Reason = "x" } },
            new Request { BanMember = new BanMemberRequest { AccountId = member, Reason = "x" } },
            new Request { LiftBan = new LiftBanRequest { AccountId = (ulong)banned.Value } },
            new Request { ListBans = new ListBansRequest() },
        ];
        foreach (Request request in requests)
        {
            request.ServerId = _server;
        }

        return requests.ToDictionary(request => request.ContentCase);
    }

    private static Request Channel(string name)
    {
        return new Request { CreateChannel = new CreateChannelRequest { Kind = ChannelKind.Text, Name = name } };
    }

    private static Request Category(string name)
    {
        return new Request { CreateCategory = new CreateCategoryRequest { Name = name } };
    }

    private async Task<AccountId> SignUpAsync(string username, CancellationToken cancellationToken)
    {
        return await _test.Accounts.SignUpAsync(username, cancellationToken);
    }

    private async Task JoinAsync(AccountId account)
    {
        await _test.SucceedAsync(account, new Request { ServerId = _server, JoinServer = new JoinServerRequest() });
    }

    private async Task<Reply> DoAsync(Request request)
    {
        request.ServerId = _server;
        return await _test.SucceedAsync(_owner, request);
    }
}
