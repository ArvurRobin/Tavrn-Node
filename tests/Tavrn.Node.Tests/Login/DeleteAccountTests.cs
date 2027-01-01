using System.Net;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Login;

/// <summary>Deletes accounts and restores them, from the request of the owner until nothing is left.</summary>
public sealed class DeleteAccountTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private OwnAccount? _account;
    private NodeLogin? _login;
    private AccountId _nodeAdmin;
    private AccountId _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        _anna = await _test.SignUpAsync("anna", TestEnd);
        _account = _test.CreateOwnAccount();
        _login = new NodeLogin(_test.Database, _test.Passwords, _test.SecondFactor, _test.Sessions, _test.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData(true, 1L)]
    [InlineData(false, 0L)]
    public async Task Delete_LogsOutAllDevicesAndRemembersWhatHappensToTheMessages(bool deletesMessages, long stored)
    {
        await _test.StartSessionAsync(_anna, TestEnd);

        Assert.Equal(LoginError.None, await DeleteAsync(_anna, deletesMessages));

        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(*) FROM sessions", TestEnd));
        Assert.Equal(
            stored,
            await _test.ReadAsync("SELECT deletes_messages FROM accounts WHERE username = 'anna'", TestEnd));
        Assert.False(await _test.Accounts.IsUsernameFreeAsync("anna", TestEnd));
    }

    [Fact]
    public async Task Delete_WithAWrongCode_IsRefused()
    {
        Session session = await _test.StartSessionAsync(_anna, TestEnd);
        var request = new DeleteAccountRequest(DeletesMessages: true, "000000");

        LoginProblem problem = await _account!.DeleteAsync(session, request, TestEnd);

        Assert.Equal(LoginError.WrongCode, problem.Error);
        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(deleted_at) FROM accounts", TestEnd));
    }

    [Fact]
    public async Task Delete_TheLastNodeAdmin_IsRefused()
    {
        Assert.Equal(LoginError.LastNodeAdmin, await DeleteAsync(_nodeAdmin));

        // A second one who cannot log in at the moment does not help.
        await _test.RunAsync(
            "UPDATE accounts SET is_node_admin = 1, suspended_at = 1, suspension_reason = '-' WHERE username = 'anna'",
            TestEnd);
        Assert.Equal(LoginError.LastNodeAdmin, await DeleteAsync(_nodeAdmin));

        await _test.RunAsync("UPDATE accounts SET suspended_at = NULL, suspension_reason = NULL", TestEnd);
        Assert.Equal(LoginError.None, await DeleteAsync(_nodeAdmin));
        Assert.Equal(LoginError.LastNodeAdmin, await DeleteAsync(_anna));
    }

    [Fact]
    public async Task LogIn_ToADeletedAccount_TellsOnlyTheOwnerAndRestoresOnlyOnRequest()
    {
        await DeleteAsync(_anna, deletesMessages: true);
        long restorableUntil = (_test.Clock.Now + AccountArchive.Lifetime).ToUnixTimeMilliseconds();
        string code = _test.ShowNextCode();

        LoginProblem stranger = await LogInAsync("wrong horse battery", code, restoresAccount: true);
        Assert.Equal(LoginError.WrongLogin, stranger.Error);
        LoginProblem guess = await LogInAsync(TestAccounts.Password, "000000", restoresAccount: true);
        Assert.Equal(LoginError.WrongLogin, guess.Error);
        LoginProblem owner = await LogInAsync(TestAccounts.Password, code, restoresAccount: false);
        Assert.Equal(new LoginProblem(LoginError.AccountDeleted, RestorableUntil: restorableUntil), owner);

        // The code is not used up yet, so the page can send it again at once.
        LoginProblem restored = await LogInAsync(TestAccounts.Password, code, restoresAccount: true);
        Assert.Equal(LoginProblem.None, restored);
        Assert.Equal(
            0L,
            await _test.ReadAsync("SELECT COUNT(deleted_at) + SUM(deletes_messages) FROM accounts", TestEnd));
    }

    [Fact]
    public async Task LogIn_ToASuspendedAndDeletedAccount_ShowsTheSuspension()
    {
        await _test.Care.SuspendAsync(_nodeAdmin, _anna, "Spam", TestEnd);
        await ArchiveAsync(_anna);

        LoginProblem problem = await LogInAsync(TestAccounts.Password, _test.ShowCode(), restoresAccount: true);

        Assert.Equal(new LoginProblem(LoginError.Suspended, Reason: "Spam"), problem);
    }

    [Fact]
    public async Task Restore_IsOnlyForNodeAdminsAndForDeletedAccounts()
    {
        AccountId bert = await _test.SignUpAsync("bert", TestEnd);
        Assert.Equal(AccountActionError.NotFound, await _test.Care.RestoreAsync(_nodeAdmin, _anna, TestEnd));
        await ArchiveAsync(_anna);

        Assert.Equal(AccountActionError.NotAllowed, await _test.Care.RestoreAsync(bert, _anna, TestEnd));
        Assert.Equal(AccountActionError.None, await _test.Care.RestoreAsync(_nodeAdmin, _anna, TestEnd));

        LoginProblem problem = await LogInAsync(TestAccounts.Password, _test.ShowCode(), restoresAccount: false);
        Assert.Equal(LoginProblem.None, problem);
    }

    [Fact]
    public async Task DeletedNodeAdmin_HasNoPowersAnyMore()
    {
        await _test.RunAsync("UPDATE accounts SET is_node_admin = 1", TestEnd);
        await ArchiveAsync(_nodeAdmin);

        Assert.Equal(AccountActionError.NotAllowed, await _test.Care.RestoreAsync(_nodeAdmin, _nodeAdmin, TestEnd));
    }

    [Fact]
    public async Task Search_StillShowsADeletedAccount()
    {
        await ArchiveAsync(_anna);

        (IReadOnlyList<AccountSummary> accounts, _) = await _test.Care.SearchAsync("anna", TestEnd);

        Assert.Equal(_test.Clock.Now.ToUnixTimeMilliseconds(), Assert.Single(accounts).DeletedAt);
    }

    [Fact]
    public async Task AfterThirtyDays_OnlyTheNumberOfTheAccountIsLeft()
    {
        await _account!.ChangeUsernameAsync(
            await _test.StartSessionAsync(_anna, TestEnd),
            new ChangeUsernameRequest("clara", _test.ShowNextCode()),
            TestEnd);
        await _test.RunAsync($"UPDATE accounts SET email = 'a@example.org' WHERE account_id = {_anna.Value}", TestEnd);
        await DeleteAsync(_anna);

        _test.Clock.Now += AccountArchive.Lifetime - TimeSpan.FromDays(1);
        await EmptyArchiveAsync();
        Assert.Equal(_anna, await _test.FindIdAsync("clara", TestEnd));

        _test.Clock.Now += TimeSpan.FromDays(1);
        await _test.CleanUpUntilAsync("SELECT COUNT(*) = 1 FROM accounts WHERE username IS NOT NULL", TestEnd);

        Assert.Equal(1L, await _test.ReadAsync(
            $"""
            SELECT COUNT(*) FROM accounts
            WHERE account_id = {_anna.Value} AND created_at = 0 AND last_used_at = 0
                AND COALESCE(username, password_hash, email, deleted_at, suspended_at, warned_at) IS NULL
            """,
            TestEnd));
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM authenticators", TestEnd));
        Assert.Equal(2L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(*) FROM reserved_usernames", TestEnd));
        Assert.True(await _test.Accounts.IsUsernameFreeAsync("anna", TestEnd));
        Assert.True(await _test.Accounts.IsUsernameFreeAsync("clara", TestEnd));
    }

    private async Task<LoginError> DeleteAsync(AccountId account, bool deletesMessages = false)
    {
        Session session = await _test.StartSessionAsync(account, TestEnd);
        var request = new DeleteAccountRequest(deletesMessages, _test.ShowNextCode());
        return (await _account!.DeleteAsync(session, request, TestEnd)).Error;
    }

    private async Task ArchiveAsync(AccountId account)
    {
        Assert.Equal(ArchiveResult.Archived, await _test.Database.WriteAsync(
            connection => AccountArchive.Add(connection, account, deletesMessages: false, _test.Clock.Now),
            TestEnd));
    }

    private async Task EmptyArchiveAsync()
    {
        await _test.Database.WriteAsync(connection => AccountArchive.Empty(connection, _test.Clock.Now), TestEnd);
    }

    private async Task<LoginProblem> LogInAsync(string password, string code, bool restoresAccount)
    {
        var request = new LoginRequest("anna", password, code, "Test", IsBrowser: false, restoresAccount);
        (LoginProblem problem, SessionKey? key) = await _login!.LogInAsync(request, IPAddress.Loopback, TestEnd);
        Assert.Equal(problem.Error == LoginError.None, key is not null);
        return problem;
    }
}
