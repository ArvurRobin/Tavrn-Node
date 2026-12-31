using OtpNet;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Login;

public sealed class OwnAccountTests : IAsyncLifetime
{
    private const string NewPassword = "another long password";

    private readonly TestAccounts _test = new();
    private OwnAccount? _account;
    private AccountId _anna;
    private AccountId _bert;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.Accounts.SignUpAsync(_test.NewAccount("anna"), isWaiting: false, TestEnd);
        await _test.Accounts.SignUpAsync(_test.NewAccount("bert"), isWaiting: false, TestEnd);
        _anna = await _test.FindIdAsync("anna", TestEnd);
        _bert = await _test.FindIdAsync("bert", TestEnd);
        _account = new OwnAccount(
            _test.Database,
            _test.Passwords,
            _test.SecondFactor,
            _test.Sessions,
            new AuthenticatorTicket(_test.Keys, _test.Clock),
            _test.Keys,
            _test.Mail,
            _test.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Read_ShowsOnlyTheOwnSessions()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        await StartSessionAsync(_anna, "Computer");
        await StartSessionAsync(_bert, "Bert's phone");

        AccountState state = await _account!.ReadAsync(phone, TestEnd);

        Assert.Equal("anna", state.Username);
        Assert.False(state.IsNodeAdmin);
        Assert.Equal(2, state.BackupCodeCount);
        Assert.Equal(phone.Id, state.CurrentSessionId);
        Assert.Equal(["Computer", "Phone"], state.Sessions.Select(session => session.DeviceName).Order());
    }

    [Fact]
    public async Task EndSessions_OneOfSomeoneElse_ChangesNothing()
    {
        Session anna = await StartSessionAsync(_anna, "Phone");
        Session bert = await StartSessionAsync(_bert, "Phone");

        var request = new EndSessionsRequest(bert.Id, _test.ShowCode());
        Assert.Equal(LoginProblem.None, await _account!.EndSessionsAsync(anna, request, TestEnd));

        Assert.Equal(2L, await CountSessionsAsync());
    }

    [Fact]
    public async Task EndSessions_OneOrAllOthers_KeepsTheOneThatAsks()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        Session computer = await StartSessionAsync(_anna, "Computer");
        await StartSessionAsync(_anna, "Tablet");
        await StartSessionAsync(_anna, "Television");
        await StartSessionAsync(_bert, "Bert's phone");

        await _account!.EndSessionsAsync(phone, new EndSessionsRequest(computer.Id, _test.ShowCode()), TestEnd);
        Assert.Equal(4L, await CountSessionsAsync());

        await _account.EndSessionsAsync(phone, new EndSessionsRequest(null, _test.ShowNextCode()), TestEnd);
        Assert.Equal(2L, await CountSessionsAsync());
        Assert.Equal("Phone", (await _account.ReadAsync(phone, TestEnd)).Sessions.Single().DeviceName);
    }

    [Fact]
    public async Task ChangePassword_LogsOutTheOtherDevices()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        await StartSessionAsync(_anna, "Computer");

        var request = new ChangePasswordRequest(NewPassword, _test.ShowCode());
        Assert.Equal(LoginProblem.None, await _account!.ChangePasswordAsync(phone, request, TestEnd));

        Assert.True(await HasPasswordAsync(NewPassword));
        Assert.Equal(1L, await CountSessionsAsync());
    }

    [Fact]
    public async Task EveryChange_WithAWrongCode_IsRefusedAndChangesNothing()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        await StartSessionAsync(_anna, "Computer");
        (byte[] ticket, string newCode) = await PrepareAsync(phone);

        LoginProblem[] problems =
        [
            await _account!.EndSessionsAsync(phone, new EndSessionsRequest(null, "000000"), TestEnd),
            await _account.ChangePasswordAsync(phone, new ChangePasswordRequest(NewPassword, "000000"), TestEnd),
            (await _account.ReplaceBackupCodesAsync(phone, new NewBackupCodesRequest("000000"), TestEnd)).Problem,
            await _account.ChangeAuthenticatorAsync(
                phone,
                new ChangeAuthenticatorRequest(ticket, newCode, "000000"),
                TestEnd),
        ];

        Assert.All(problems, problem => Assert.Equal(LoginError.WrongCode, problem.Error));
        Assert.Equal(2L, await CountSessionsAsync());
        Assert.True(await HasPasswordAsync(TestAccounts.Password));
        Assert.Equal(4L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
        Assert.True(await ConfirmAsync(_anna, _test.ShowCode()));
    }

    [Fact]
    public async Task Changes_AfterFiveWrongCodes_HaveToWait()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        for (int count = 0; count < 5; count++)
        {
            await _account!.EndSessionsAsync(phone, new EndSessionsRequest(null, "000000"), TestEnd);
        }

        var request = new EndSessionsRequest(null, _test.ShowCode());
        LoginProblem problem = await _account!.EndSessionsAsync(phone, request, TestEnd);

        Assert.Equal(new LoginProblem(LoginError.TooManyTries, TimeSpan.FromSeconds(30)), problem);
    }

    [Fact]
    public async Task ChangePassword_ToATooShortOne_IsRefusedAndKeepsTheCode()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        string code = _test.ShowCode();

        LoginProblem problem =
            await _account!.ChangePasswordAsync(phone, new ChangePasswordRequest("short", code), TestEnd);

        Assert.Equal(LoginError.InvalidPassword, problem.Error);
        Assert.True(await ConfirmAsync(_anna, code));
    }

    [Fact]
    public async Task ReplaceBackupCodes_MakesTheOldOnesOfThisAccountWorthless()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");

        (_, NewBackupCodes? codes) =
            await _account!.ReplaceBackupCodesAsync(phone, new NewBackupCodesRequest(_test.ShowCode()), TestEnd);

        Assert.Equal(10, codes!.BackupCodes.Distinct().Count());
        Assert.False(await ConfirmAsync(_anna, _test.BackupCodes[0].Reveal()));
        Assert.True(await ConfirmAsync(_anna, codes.BackupCodes[0]));
        Assert.True(await ConfirmAsync(_bert, _test.BackupCodes[0].Reveal()));
    }

    [Fact]
    public async Task ChangeAuthenticator_WithABackupCode_ReplacesALostOne()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        (byte[] ticket, string newCode) = await PrepareAsync(phone);

        var request = new ChangeAuthenticatorRequest(ticket, newCode, _test.BackupCodes[0].Reveal());
        Assert.Equal(LoginProblem.None, await _account!.ChangeAuthenticatorAsync(phone, request, TestEnd));

        Assert.False(await ConfirmAsync(_anna, _test.ShowCode()));
        Assert.False(await ConfirmAsync(_anna, newCode));
        Assert.True(await ConfirmAsync(_bert, _test.ShowCode()));
    }

    [Fact]
    public async Task ChangeAuthenticator_TooLateOrWithTheOldCodeTwice_IsRefused()
    {
        Session phone = await StartSessionAsync(_anna, "Phone");
        (byte[] ticket, string newCode) = await PrepareAsync(phone);

        var request = new ChangeAuthenticatorRequest(ticket, "000000", _test.ShowCode());
        LoginProblem problem = await _account!.ChangeAuthenticatorAsync(phone, request, TestEnd);
        Assert.Equal(LoginError.WrongAuthenticatorCode, problem.Error);

        _test.Clock.Now += TimeSpan.FromMinutes(30);
        problem = await _account.ChangeAuthenticatorAsync(phone, request with { NewCode = newCode }, TestEnd);
        Assert.Equal(LoginError.AuthenticatorExpired, problem.Error);
    }

    private async Task<(byte[] Ticket, string Code)> PrepareAsync(Session session)
    {
        NewAuthenticator prepared = await _account!.PrepareAuthenticatorAsync(session, TestEnd);
        byte[] secret = Base32Encoding.ToBytes(prepared.Authenticator.Secret);
        return (prepared.Ticket, new Totp(secret).ComputeTotp(_test.Clock.Now.UtcDateTime));
    }

    private async Task<Session> StartSessionAsync(AccountId account, string deviceName)
    {
        SessionKey key = await _test.Database.WriteAsync(
            connection => _test.Sessions.Start(connection, account, deviceName),
            TestEnd);
        return (await _test.Sessions.FindAsync(key, TestEnd)).Session!;
    }

    private async Task<bool> HasPasswordAsync(string password)
    {
        LoginRow? row = await _test.Database.ReadAsync(
            connection => AccountStore.FindLogin(connection, "anna"),
            TestEnd);
        return await _test.Passwords.MatchesAsync(password, row!.PasswordHash, TestEnd);
    }

    private async Task<bool> ConfirmAsync(AccountId account, string code)
    {
        return await _test.Database.WriteAsync(
            connection => _test.SecondFactor.TryUse(connection, account, code),
            TestEnd);
    }

    private async Task<long> CountSessionsAsync()
    {
        return (long)await _test.ReadAsync("SELECT COUNT(*) FROM sessions", TestEnd);
    }
}
