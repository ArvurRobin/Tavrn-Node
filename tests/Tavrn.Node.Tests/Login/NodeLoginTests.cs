using System.Net;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Login;

public sealed class NodeLoginTests : IAsyncLifetime
{
    private static readonly IPAddress s_address = IPAddress.Parse("192.0.2.1");

    private readonly TestAccounts _test = new();
    private NodeLogin? _login;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.Accounts.TryCreateFirstNodeAdminAsync(_test.NewAccount("Admin"), serverName: null, TestEnd);
        await _test.Accounts.SignUpAsync(_test.NewAccount("anna"), isWaiting: false, TestEnd);
        _login = new NodeLogin(_test.Database, _test.Passwords, _test.SecondFactor, _test.Sessions, _test.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData("anna", false)]
    [InlineData("ADMIN", true)]
    public async Task LogIn_WithEverythingRight_StartsASession(string username, bool isNodeAdmin)
    {
        SessionKey key = await LogInAsync(username, _test.ShowCode());

        (Session? session, _) = await _test.Sessions.FindAsync(key, TestEnd);
        Assert.Equal(username, session!.Username, ignoreCase: true);
        Assert.Equal(isNodeAdmin, session.IsNodeAdmin);
        Assert.Equal(32L, await _test.ReadAsync("SELECT length(key_hash) FROM sessions", TestEnd));
    }

    [Theory]
    [InlineData("nobody", TestAccounts.Password)]
    [InlineData("not allowed!", TestAccounts.Password)]
    [InlineData("anna", "wrong horse battery")]
    [InlineData("anna", "")]
    public async Task LogIn_WithAWrongNameOrPassword_IsRefusedAndKeepsTheCode(string username, string password)
    {
        string code = _test.ShowCode();

        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync(username, password, code));

        await LogInAsync("anna", code);
    }

    [Fact]
    public async Task LogIn_WithAWrongOrUsedCode_IsRefused()
    {
        string code = _test.ShowCode();
        await LogInAsync("anna", code);

        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, code));
        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, "000000"));
        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, ""));
        await LogInAsync("anna", _test.ShowNextCode());
    }

    [Fact]
    public async Task LogIn_WithABackupCode_WorksOnceAndOnlyForItsOwner()
    {
        string code = _test.BackupCodes[0].Reveal();
        await LogInAsync("anna", code);

        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, code));
        Assert.Equal(3L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
        Assert.Equal(
            LoginError.WrongLogin,
            await TryLogInAsync("anna", TestAccounts.Password, OneTimeCode.Create().Reveal()));
    }

    [Fact]
    public async Task LogIn_TwiceAtOnceWithTheSameCode_StartsOnlyOneSession()
    {
        string code = _test.ShowCode();

        LoginError[] errors = await Task.WhenAll(
            TryLogInAsync("anna", TestAccounts.Password, code),
            TryLogInAsync("anna", TestAccounts.Password, code));

        Assert.Single(errors, LoginError.None);
        Assert.Single(errors, LoginError.WrongLogin);
    }

    [Fact]
    public async Task LogIn_WhileWaitingForApproval_IsRefusedOnlyThenWithThatReason()
    {
        await _test.Accounts.SignUpAsync(_test.NewAccount("bert"), isWaiting: true, TestEnd);

        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("bert", "wrong horse battery", _test.ShowCode()));
        Assert.Equal(
            LoginError.WaitingForApproval,
            await TryLogInAsync("bert", TestAccounts.Password, _test.ShowCode()));
        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(*) FROM sessions", TestEnd));
    }

    [Fact]
    public async Task LogIn_WhileSuspended_ShowsTheReasonOnlyToTheOwnerAndKeepsTheCode()
    {
        AccountId admin = await _test.FindIdAsync("Admin", TestEnd);
        AccountId anna = await _test.FindIdAsync("anna", TestEnd);
        await _test.Care.SuspendAsync(admin, anna, "Spam", TestEnd);
        string code = _test.BackupCodes[0].Reveal();

        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", "wrong horse battery", code));
        Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, "000000"));
        LoginRequest request = CreateRequest("anna", TestAccounts.Password, code);
        (LoginProblem problem, SessionKey? key) = await _login!.LogInAsync(request, s_address, TestEnd);
        Assert.Equal(new LoginProblem(LoginError.Suspended, Reason: "Spam"), problem);
        Assert.Null(key);

        await _test.Care.LiftSuspensionAsync(admin, anna, TestEnd);
        await LogInAsync("anna", code);
    }

    [Theory]
    [InlineData("anna")]
    [InlineData("nobody")]
    public async Task LogIn_AfterFiveWrongTries_HasToWaitEvenWithTheRightPassword(string username)
    {
        for (int count = 0; count < 5; count++)
        {
            await TryLogInAsync(username, "wrong horse battery", "000000");
        }

        LoginRequest request = CreateRequest(username, TestAccounts.Password, _test.ShowCode());
        (LoginProblem problem, SessionKey? key) = await _login!.LogInAsync(request, s_address, TestEnd);
        Assert.Equal(new LoginProblem(LoginError.TooManyTries, TimeSpan.FromSeconds(30)), problem);
        Assert.Null(key);

        await LogInAsync("Admin", _test.ShowCode());
    }

    [Fact]
    public async Task LogIn_AfterTheWait_WorksAndForgetsTheWrongTries()
    {
        for (int count = 0; count < 5; count++)
        {
            await TryLogInAsync("anna", TestAccounts.Password, "000000");
        }

        await LogInAsync("anna", _test.ShowNextCode());
        for (int count = 0; count < 5; count++)
        {
            Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("anna", TestAccounts.Password, "000000"));
        }
    }

    [Fact]
    public async Task LogIn_VeryOftenFromOneAddress_IsRefusedForThatAddressOnly()
    {
        // Names that no account can have cost no slow password check.
        for (int count = 0; count < 60; count++)
        {
            Assert.Equal(LoginError.WrongLogin, await TryLogInAsync("!", "", ""));
        }

        Assert.Equal(LoginError.TooManyTries, await TryLogInAsync("!", "", ""));
        LoginRequest request = CreateRequest("anna", TestAccounts.Password, _test.ShowCode());
        (LoginProblem problem, _) = await _login!.LogInAsync(request, IPAddress.Parse("192.0.2.2"), TestEnd);
        Assert.Equal(LoginError.None, problem.Error);
    }

    private static LoginRequest CreateRequest(string username, string password, string code)
    {
        return new LoginRequest(username, password, code, "Test", IsBrowser: false);
    }

    private async Task<SessionKey> LogInAsync(string username, string code)
    {
        LoginRequest request = CreateRequest(username, TestAccounts.Password, code);
        (LoginProblem problem, SessionKey? key) = await _login!.LogInAsync(request, s_address, TestEnd);
        Assert.Equal(LoginProblem.None, problem);
        return key!;
    }

    private async Task<LoginError> TryLogInAsync(string username, string password, string code)
    {
        LoginRequest request = CreateRequest(username, password, code);
        return (await _login!.LogInAsync(request, s_address, TestEnd)).Problem.Error;
    }
}
