using System.Net;
using OtpNet;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Reset;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Reset;

public sealed class LoginResetTests : IAsyncLifetime
{
    private const string NewPassword = "another long password";

    private readonly TestAccounts _test = new();
    private LoginReset? _reset;
    private string _code = "";

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        AccountId nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        AccountId anna = await _test.SignUpAsync("anna", TestEnd);
        var ticket = new AuthenticatorTicket(_test.Keys, _test.Clock);
        _reset = new LoginReset(_test.Database, _test.Passwords, ticket, _test.Keys, _test.Clock);

        ResetResult result = await _test.Care.ResetLoginAsync(nodeAdmin, anna, _test.ShowCode(), TestEnd);
        _code = result.Code!.Reveal();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Start_NamesTheAccount()
    {
        (ResetError error, ResetState? state) =
            await _reset!.StartAsync(new ResetCodeRequest(_code), isEncrypted: true, TestEnd);

        Assert.Equal(ResetError.None, error);
        Assert.Equal(new ResetState("Tavrn Node", "anna", IsEncrypted: true), state);
    }

    [Fact]
    public async Task Complete_GivesTheAccountANewLogin()
    {
        (ResetError error, CompletedReset? completed) = await _reset!.CompleteAsync(await FillInAsync(), TestEnd);

        Assert.Equal(ResetError.None, error);
        Assert.Equal(10, completed!.BackupCodes.Distinct().Count());
        Assert.Equal(LoginError.WrongLogin, await LogInAsync(TestAccounts.Password, completed.BackupCodes[0]));
        Assert.Equal(LoginError.WrongLogin, await LogInAsync(NewPassword, _test.BackupCodes[0].Reveal()));
        Assert.Equal(LoginError.None, await LogInAsync(NewPassword, completed.BackupCodes[0]));
        await AssertCodeRefusedAsync(_code);
    }

    [Fact]
    public async Task Complete_TwiceAtOnce_WorksOnlyOnce()
    {
        CompleteResetRequest request = await FillInAsync();

        (ResetError Error, CompletedReset? Completed)[] results = await Task.WhenAll(
            _reset!.CompleteAsync(request, TestEnd),
            _reset.CompleteAsync(request, TestEnd));

        Assert.Single(results, result => result.Error == ResetError.None);
        Assert.Single(results, result => result.Error == ResetError.InvalidCode);
        Assert.Equal(12L, await _test.ReadAsync("SELECT COUNT(*) FROM backup_codes", TestEnd));
    }

    [Fact]
    public async Task EveryStep_WithAWrongOrExpiredCode_IsRefused()
    {
        await AssertCodeRefusedAsync("");
        await AssertCodeRefusedAsync(OneTimeCode.Create().Reveal());

        _test.Clock.Now += AccountCare.ResetLifetime;
        await AssertCodeRefusedAsync(_code);
    }

    [Fact]
    public async Task Complete_WithWrongEntries_IsRefusedAndKeepsTheCode()
    {
        CompleteResetRequest request = await FillInAsync();

        await AssertRefusedAsync(request with { Password = "short" }, ResetError.InvalidPassword);
        await AssertRefusedAsync(request with { Ticket = [1, 2, 3] }, ResetError.AuthenticatorExpired);
        await AssertRefusedAsync(request with { AuthenticatorCode = "abc" }, ResetError.WrongAuthenticatorCode);
        Assert.Equal(ResetError.None, (await _reset!.CompleteAsync(request, TestEnd)).Error);
    }

    [Fact]
    public async Task ExpiredEntryCleaner_DeletesExpiredResets()
    {
        _test.Clock.Now += AccountCare.ResetLifetime;
        using var cleaner = new ExpiredEntryCleaner(_test.Database, _test.Clock);
        await cleaner.StartAsync(TestEnd);

        // It works in the background. If it never deletes anything, the time limit of the tests ends this.
        while ((long)await _test.ReadAsync("SELECT COUNT(*) FROM login_resets", TestEnd) > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestEnd);
        }

        await cleaner.StopAsync(TestEnd);
    }

    private async Task<CompleteResetRequest> FillInAsync()
    {
        (_, PreparedLogin? prepared) = await _reset!.PrepareAsync(new ResetCodeRequest(_code), TestEnd);
        byte[] secret = Base32Encoding.ToBytes(prepared!.Authenticator.Secret);
        string authenticatorCode = new Totp(secret).ComputeTotp(_test.Clock.Now.UtcDateTime);
        return new CompleteResetRequest(_code, NewPassword, prepared.Ticket, authenticatorCode);
    }

    private async Task<LoginError> LogInAsync(string password, string code)
    {
        var login =
            new NodeLogin(_test.Database, _test.Passwords, _test.SecondFactor, _test.Sessions, _test.Clock);
        var request = new LoginRequest("anna", password, code, "Test", IsBrowser: false);
        return (await login.LogInAsync(request, IPAddress.Loopback, TestEnd)).Problem.Error;
    }

    private async Task AssertCodeRefusedAsync(string code)
    {
        var request = new ResetCodeRequest(code);
        Assert.Equal(ResetError.InvalidCode, (await _reset!.StartAsync(request, true, TestEnd)).Error);
        Assert.Equal(ResetError.InvalidCode, (await _reset.PrepareAsync(request, TestEnd)).Error);
        await AssertRefusedAsync(new CompleteResetRequest(code, NewPassword, [], "000000"), ResetError.InvalidCode);
    }

    private async Task AssertRefusedAsync(CompleteResetRequest request, ResetError expected)
    {
        (ResetError error, CompletedReset? completed) = await _reset!.CompleteAsync(request, TestEnd);
        Assert.Equal(expected, error);
        Assert.Null(completed);
    }
}
