using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

/// <summary>What Node Admins do with the Servers of others.</summary>
public sealed class ServerAdministrationTests : IAsyncLifetime
{
    private readonly TestServers _test = new();
    private ServerAdministration _administration = null!;
    private ServerSupervision _supervision = null!;
    private AccountId _nodeAdmin;
    private string _tavern = "";

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _administration =
            new ServerAdministration(_test.Accounts.Database, _test.Accounts.Clock);
        _supervision =
            new ServerSupervision(_test.Accounts.Database, _test.Accounts.Permissions, _test.Accounts.Clock);
        _nodeAdmin = await _test.Accounts.CreateNodeAdminAsync("Admin", TestEnd);
        _tavern = Assert.Single((await _administration.SearchAsync("tav", TestEnd)).Servers).ServerId;
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Suspension_ClosesTheServerUntilItIsLifted()
    {
        AccountId member = await _test.AddMemberAsync("Member");
        await SucceedAsync(_supervision.SuspendAsync(_nodeAdmin, Because("Illegal"), TestEnd));
        Assert.Equal(
            AdministrationError.NotFound,
            await _supervision.SuspendAsync(_nodeAdmin, Because("again"), TestEnd));

        // Only its Admins learn why.
        LoadedServer owners = await _test.LoadAsync(_test.Owner);
        LoadedServer members = await _test.LoadAsync(member);
        Assert.Equal((true, "Illegal"), (owners.Server.IsSuspended, owners.Server.SuspensionReason));
        Assert.Equal((true, ""), (members.Server.IsSuspended, members.Server.SuspensionReason));
        var join = new Request { JoinServer = new JoinServerRequest() };
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_nodeAdmin, join));

        await SucceedAsync(_supervision.LiftSuspensionAsync(_nodeAdmin, Because("Sorted out"), TestEnd));
        Assert.Single((await _test.LoadAsync(member)).Access.Channels);
    }

    [Fact]
    public async Task ServerDeletedByANodeAdmin_CanOnlyBeRestoredByOne()
    {
        await SucceedAsync(_supervision.DeleteAsync(_nodeAdmin, Because("Abandoned"), TestEnd));

        var restore = new Request { RestoreServer = new RestoreServerRequest() };
        Assert.Equal(ErrorCode.NotFound, await _test.FailAsync(_test.Owner, restore));

        await SucceedAsync(_supervision.RestoreAsync(_nodeAdmin, Because("A mistake"), TestEnd));
        Assert.Single((await _test.LoadAsync(_test.Owner)).Access.Channels);
    }

    [Fact]
    public async Task NewOwner_MustBeAMember()
    {
        AccountId anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
        var request = new NameOwnerRequest(_tavern, "anna", "The Owner is gone");
        Assert.Equal(
            AdministrationError.NotAMember,
            await _supervision.NameOwnerAsync(_nodeAdmin, request, TestEnd));
        Assert.Equal(
            AdministrationError.NotAMember,
            await _supervision.NameOwnerAsync(_nodeAdmin, request with { Username = "nobody" }, TestEnd));

        await _test.SucceedAsync(anna, new Request { JoinServer = new JoinServerRequest() });
        await SucceedAsync(_supervision.NameOwnerAsync(_nodeAdmin, request, TestEnd));
        Assert.True((await _test.FindAccessAsync(anna))!.IsOwner);
        Assert.Equal(
            "Anna",
            Assert.Single((await _administration.SearchAsync("tavern", TestEnd)).Servers).Owner);
    }

    [Fact]
    public async Task EveryAction_NeedsAReasonAndStandsInBothLogs()
    {
        Assert.Equal(
            AdministrationError.InvalidReason,
            await _supervision.DeleteAsync(_nodeAdmin, Because(" "), TestEnd));
        await SucceedAsync(_supervision.SuspendAsync(_nodeAdmin, Because("Illegal"), TestEnd));
        await SucceedAsync(_supervision.LiftSuspensionAsync(_nodeAdmin, Because("Sorted out"), TestEnd));

        LogEntry onServer = (await _test.ReadLogAsync())[1];
        NodeLogEntry onNode = (await _administration.ReadLogAsync(0, TestEnd)).Entries[1];

        Assert.Equal((LoggedAction.ServerSuspended, "Illegal", true),
            (onServer.Action, onServer.Reason, onServer.IsByNodeAdmin));
        Assert.Equal(("ServerSuspended", "Illegal", "Admin", "Tavern"),
            (onNode.Action, onNode.Reason, onNode.Actor, onNode.Subject));
    }

    [Fact]
    public async Task Limit_AppliesOnlyToItsServer()
    {
        const int Setting = (int)ServerSetting.StorageMegabytes;
        ByteString inn = await _test.CreateServerAsync(_test.Owner, "Inn");
        var request = new ServerLimitRequest(_tavern, Setting, Highest: 100, "Too full");
        await SucceedAsync(_supervision.SaveLimitAsync(_nodeAdmin, request, TestEnd));
        Assert.Equal((100u, 5120u), (await ReadStorageAsync(_test.Tavern), await ReadStorageAsync(inn)));
        Assert.Equal(
            new ServerLimit(Setting, 100),
            Assert.Single(Assert.Single((await _administration.SearchAsync("tavern", TestEnd)).Servers).Limits));

        await SucceedAsync(_supervision.SaveLimitAsync(_nodeAdmin, request with { Highest = null }, TestEnd));
        Assert.Equal(5120u, await ReadStorageAsync(_test.Tavern));
        Assert.Equal(
            AdministrationError.InvalidServerLimit,
            await _supervision.SaveLimitAsync(_nodeAdmin, request with { Highest = -1 }, TestEnd));
    }

    [Theory]
    [InlineData(20, 10, 30, true)]
    [InlineData(5, 10, 30, false)]
    [InlineData(40, 10, 30, false)]
    [InlineData(20, -1, 30, false)]
    [InlineData(20, 10, 1L << 31, false)]
    public async Task DefaultAndLimits_MustFitTogether(long byDefault, long lowest, long highest, bool isAllowed)
    {
        var request = new AdministeredSetting((int)ServerSetting.StorageMegabytes, byDefault, lowest, highest);

        AdministrationError error = await _administration.SaveSettingAsync(_nodeAdmin, request, TestEnd);

        Assert.Equal(isAllowed ? AdministrationError.None : AdministrationError.InvalidServerLimit, error);
        Assert.Equal(isAllowed ? (uint)byDefault : 5120u, await ReadStorageAsync(_test.Tavern));
    }

    [Fact]
    public async Task Creators_CanBeChosenOneByOne()
    {
        AccountId anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
        var creation = new ServerCreationRequest(ServerCreationMode.ChosenAccounts, ServersPerAccount: 3);
        await SucceedAsync(_administration.SaveCreationAsync(_nodeAdmin, creation, TestEnd));
        await SucceedAsync(
            _administration.SetCreatorAsync(_nodeAdmin, new ServerCreatorRequest("Anna", true), TestEnd));
        Assert.Equal("Anna", Assert.Single((await _administration.ReadAsync(TestEnd)).Creators).Username);
        var create = new Request
        {
            CreateServer = new CreateServerRequest { Name = "Inn", DisplayName = "Inn", JoinMode = JoinMode.Invite },
        };
        await _test.SucceedAsync(anna, create);

        await SucceedAsync(
            _administration.SetCreatorAsync(_nodeAdmin, new ServerCreatorRequest("Anna", false), TestEnd));
        create = new Request
        {
            CreateServer = new CreateServerRequest { Name = "Bar", DisplayName = "Bar", JoinMode = JoinMode.Invite },
        };
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailAsync(anna, create));
        Assert.Equal(
            AdministrationError.InvalidServerCreation,
            await _administration.SaveCreationAsync(_nodeAdmin, creation with { ServersPerAccount = 0 }, TestEnd));
    }

    [Fact]
    public async Task SomeoneElse_CannotDoAnyOfIt()
    {
        AccountId stranger = await _test.Accounts.SignUpAsync("Stranger", TestEnd);
        var limit = new ServerLimitRequest(_tavern, Setting: 1, Highest: 1, "x");
        var setting = new AdministeredSetting(1, 1, 1, 1);
        Task<AdministrationError>[] tries =
        [
            _supervision.SuspendAsync(stranger, Because("x"), TestEnd),
            _supervision.DeleteAsync(stranger, Because("x"), TestEnd),
            _supervision.NameOwnerAsync(stranger, new NameOwnerRequest(_tavern, "Owner", "x"), TestEnd),
            _supervision.SaveLimitAsync(stranger, limit, TestEnd),
            _administration.SaveSettingAsync(stranger, setting, TestEnd),
            _administration.SetCreatorAsync(stranger, new ServerCreatorRequest("Stranger", true), TestEnd),
            _administration.SaveCreationAsync(
                stranger,
                new ServerCreationRequest(ServerCreationMode.Everyone, 1),
                TestEnd),
        ];

        Assert.All(await Task.WhenAll(tries), error => Assert.Equal(AdministrationError.NotAllowed, error));
        Assert.Empty((await _administration.ReadLogAsync(0, TestEnd)).Entries);
    }

    private static async Task SucceedAsync(Task<AdministrationError> action)
    {
        Assert.Equal(AdministrationError.None, await action);
    }

    private ServerActionRequest Because(string reason)
    {
        return new ServerActionRequest(_tavern, reason);
    }

    private async Task<uint> ReadStorageAsync(ByteString server)
    {
        var read = new Request { ServerId = server, ReadSettings = new ReadSettingsRequest() };
        return (await _test.SucceedAsync(_test.Owner, read)).SettingList.Settings
            .Single(one => one.Setting == ServerSetting.StorageMegabytes).Value;
    }
}
