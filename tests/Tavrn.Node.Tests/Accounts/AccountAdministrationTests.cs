using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class AccountAdministrationTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private AccountId _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.Accounts.TryCreateFirstNodeAdminAsync(_test.NewAccount("Admin"), TestEnd);
        _nodeAdmin = await _test.FindIdAsync("Admin", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task CreateInvite_CanBeUsedOnce()
    {
        OneTimeCode code = await InviteAsync(username: null);

        Assert.Equal(SignUpResult.Created, await SignUpAsync("anna", code));
        Assert.Equal(SignUpResult.InvalidInvite, await SignUpAsync("bert", code));
        Assert.Null(await _test.Accounts.FindInviteAsync(code, TestEnd));
    }

    [Fact]
    public async Task Invite_UsedByTwoPeopleAtOnce_CreatesOnlyOneAccount()
    {
        OneTimeCode code = await InviteAsync(username: null);

        SignUpResult[] results = await Task.WhenAll(SignUpAsync("anna", code), SignUpAsync("bert", code));

        Assert.Single(results, SignUpResult.Created);
        Assert.Single(results, SignUpResult.InvalidInvite);
    }

    [Fact]
    public async Task CreateInvite_WithUsername_KeepsTheNameForItsOwner()
    {
        OneTimeCode code = await InviteAsync("Anna");

        Assert.False(await _test.Accounts.IsUsernameFreeAsync("ANNA", TestEnd));
        Assert.Equal(
            SignUpResult.UsernameTaken,
            await _test.Accounts.SignUpAsync(_test.NewAccount("anna"), isWaiting: false, TestEnd));
        Assert.Equal(SignUpResult.InvalidInvite, await SignUpAsync("bert", code));
        Assert.Equal(SignUpResult.Created, await SignUpAsync("Anna", code));
    }

    [Fact]
    public async Task Invite_AfterThirtyDays_IsInvalidAndItsNameIsFreeAgain()
    {
        OneTimeCode code = await InviteAsync("Anna");

        _test.Clock.Now += AccountAdministration.InviteLifetime;

        Assert.Null(await _test.Accounts.FindInviteAsync(code, TestEnd));
        Assert.Equal(SignUpResult.InvalidInvite, await SignUpAsync("Anna", code));
        Assert.True(await _test.Accounts.IsUsernameFreeAsync("Anna", TestEnd));
        await InviteAsync("Anna");
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM node_invites", TestEnd));
    }

    [Fact]
    public async Task ExpiredEntryCleaner_DeletesOnlyExpiredInvitations()
    {
        await InviteAsync("Anna");
        _test.Clock.Now += AccountAdministration.InviteLifetime - TimeSpan.FromDays(1);
        await InviteAsync("Bert");
        _test.Clock.Now += TimeSpan.FromDays(1);

        using var cleaner = new ExpiredEntryCleaner(_test.Database, _test.Clock);
        await cleaner.StartAsync(TestEnd);

        // It works in the background. If it never deletes anything, the time limit of the tests ends this.
        while ((long)await _test.ReadAsync("SELECT COUNT(*) FROM node_invites", TestEnd) == 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestEnd);
        }

        Assert.Equal("Bert", await _test.ReadAsync("SELECT group_concat(username) FROM node_invites", TestEnd));
        await cleaner.StopAsync(TestEnd);
    }

    [Theory]
    [InlineData("a b", AccountActionError.InvalidUsername)]
    [InlineData("ADMIN", AccountActionError.UsernameTaken)]
    [InlineData("anna", AccountActionError.UsernameTaken)]
    public async Task CreateInvite_WithAWrongUsername_IsRefused(string username, object error)
    {
        await InviteAsync("Anna");

        (AccountActionError actual, OneTimeCode? code) =
            await _test.Administration.CreateInviteAsync(_nodeAdmin, username, email: null, TestEnd);

        Assert.Equal(error, actual);
        Assert.Null(code);
    }

    [Fact]
    public async Task CreateInvite_WithAnEmailAddress_ForgetsItOnceTheInvitationIsUsed()
    {
        (_, OneTimeCode? code) =
            await _test.Administration.CreateInviteAsync(_nodeAdmin, username: null, "anna@example.org", TestEnd);
        Assert.Equal("anna@example.org", Assert.Single(await _test.Administration.ListInvitesAsync(TestEnd)).Email);

        await SignUpAsync("anna", code!);

        Assert.Empty(await _test.Administration.ListInvitesAsync(TestEnd));
        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(email) FROM accounts", TestEnd));
    }

    [Fact]
    public async Task CreateInvite_WithAWrongEmailAddress_IsRefused()
    {
        (AccountActionError error, OneTimeCode? code) =
            await _test.Administration.CreateInviteAsync(_nodeAdmin, username: null, "anna", TestEnd);

        Assert.Equal(AccountActionError.InvalidEmail, error);
        Assert.Null(code);
    }

    [Fact]
    public async Task Approve_LetsTheAccountBeUsed()
    {
        AccountId waiting = await SignUpAndWaitAsync("anna");

        Assert.Equal(AccountActionError.None, await _test.Administration.ApproveAsync(_nodeAdmin, waiting, TestEnd));

        Assert.Equal(0L, await _test.ReadAsync("SELECT SUM(is_waiting) FROM accounts", TestEnd));
        Assert.Equal(
            AccountActionError.NotFound,
            await _test.Administration.ApproveAsync(_nodeAdmin, waiting, TestEnd));
    }

    [Fact]
    public async Task Refuse_DeletesEverythingAboutTheAccountButNothingElse()
    {
        AccountId waiting = await SignUpAndWaitAsync("anna");

        Assert.Equal(AccountActionError.None, await _test.Administration.RefuseAsync(_nodeAdmin, waiting, TestEnd));

        Assert.Equal("Admin", await _test.ReadAsync("SELECT group_concat(username) FROM accounts", TestEnd));
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM authenticators", TestEnd));
        Assert.Equal(2L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
    }

    [Fact]
    public async Task Refuse_AnAccountInUse_IsNotFoundAndChangesNothing()
    {
        Assert.Equal(
            AccountActionError.NotFound,
            await _test.Administration.RefuseAsync(_nodeAdmin, _nodeAdmin, TestEnd));

        Assert.Equal(2L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
    }

    [Fact]
    public async Task EveryAction_BySomeoneElseThanANodeAdmin_IsRefused()
    {
        await _test.Accounts.SignUpAsync(_test.NewAccount("anna"), isWaiting: false, TestEnd);
        AccountId user = await _test.FindIdAsync("anna", TestEnd);
        AccountId waiting = await SignUpAndWaitAsync("bert");

        (AccountActionError error, _) =
            await _test.Administration.CreateInviteAsync(user, username: null, email: null, TestEnd);
        Assert.Equal(AccountActionError.NotAllowed, error);
        Assert.Equal(AccountActionError.NotAllowed, await _test.Administration.ApproveAsync(user, waiting, TestEnd));
        Assert.Equal(AccountActionError.NotAllowed, await _test.Administration.RefuseAsync(user, waiting, TestEnd));
        Assert.Equal(AccountActionError.NotAllowed, await _test.Administration.CancelInviteAsync(user, [], TestEnd));
    }

    [Fact]
    public async Task ListInvites_ShowsOnlyThoseThatStillWorkAndCancelEndsThem()
    {
        await InviteAsync("Expired");
        _test.Clock.Now += AccountAdministration.InviteLifetime;
        OneTimeCode code = await InviteAsync("Anna");

        OpenInvite invite = Assert.Single(await _test.Administration.ListInvitesAsync(TestEnd));
        Assert.Equal("Anna", invite.Username);
        Assert.Equal(
            AccountActionError.None,
            await _test.Administration.CancelInviteAsync(_nodeAdmin, invite.Id, TestEnd));

        Assert.Equal(SignUpResult.InvalidInvite, await SignUpAsync("Anna", code));
        Assert.Empty(await _test.Administration.ListInvitesAsync(TestEnd));
        Assert.Equal(
            AccountActionError.NotFound,
            await _test.Administration.CancelInviteAsync(_nodeAdmin, invite.Id, TestEnd));
    }

    [Fact]
    public async Task ListWaiting_ShowsOnlyAccountsThatWait()
    {
        AccountId waiting = await SignUpAndWaitAsync("anna");

        WaitingAccount shown = Assert.Single(await _test.Administration.ListWaitingAsync(TestEnd));

        Assert.Equal(waiting, new AccountId(shown.AccountId));
        Assert.Equal("anna", shown.Username);
    }

    private async Task<OneTimeCode> InviteAsync(string? username)
    {
        (AccountActionError error, OneTimeCode? code) =
            await _test.Administration.CreateInviteAsync(_nodeAdmin, username, email: null, TestEnd);
        Assert.Equal(AccountActionError.None, error);
        return code!;
    }

    private Task<SignUpResult> SignUpAsync(string username, OneTimeCode invite)
    {
        return _test.Accounts.SignUpWithInviteAsync(_test.NewAccount(username), invite, TestEnd);
    }

    private async Task<AccountId> SignUpAndWaitAsync(string username)
    {
        SignUpResult result =
            await _test.Accounts.SignUpAsync(_test.NewAccount(username), isWaiting: true, TestEnd);
        Assert.Equal(SignUpResult.Created, result);
        return await _test.FindIdAsync(username, TestEnd);
    }
}
