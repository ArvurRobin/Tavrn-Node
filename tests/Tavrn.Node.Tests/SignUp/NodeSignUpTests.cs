using System.Net;
using OtpNet;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.SignUp;

public sealed class NodeSignUpTests : IAsyncLifetime
{
    private static readonly LegalInformation s_completeLegal =
        new("Example Group", "Street 1", "mail@example.org", MorePrivacy: "", "Be kind.");

    private static readonly IPAddress s_address = IPAddress.Parse("192.0.2.1");

    private readonly TestAccounts _test = new();
    private LegalPage? _legalPage;
    private SignUpPolicy? _policy;
    private NodeSignUp? _signUp;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.Accounts.TryCreateFirstNodeAdminAsync(_test.NewAccount("Admin"), TestEnd);
        _legalPage = new LegalPage(_test.Database);
        _policy = new SignUpPolicy(_test.Database);
        var ticket = new AuthenticatorTicket(_test.Keys, _test.Clock);
        _signUp = new NodeSignUp(_policy, _test.Accounts, _legalPage, _test.Database, ticket, _test.Clock);

        await _legalPage.SaveAsync(s_completeLegal, TestEnd);
        await ChooseAsync(SignUpMode.Open);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenSignUp_CreatesAnAccount(bool needsApproval)
    {
        await _policy!.SaveAsync(new SignUpSettings(SignUpMode.Open, needsApproval, MinimumAge: 14), TestEnd);

        (_, SignUpState? state) = await _signUp!.StartAsync(new StartSignUpRequest(""), isEncrypted: true, TestEnd);
        Assert.Equal(new SignUpState("Tavrn Node", null, 14, HasRules: true, needsApproval, IsEncrypted: true), state);

        (SignUpError error, CompletedSignUp? completed) = await CompleteAsync(await FillInAsync("anna"));

        Assert.Equal(SignUpError.None, error);
        Assert.Equal(needsApproval, completed!.IsWaiting);
        Assert.Equal(10, completed.BackupCodes.Distinct().Count());
        Assert.Equal(needsApproval ? 1L : 0L, await _test.ReadAsync("SELECT SUM(is_waiting) FROM accounts", TestEnd));
    }

    [Theory]
    [InlineData(SignUpMode.InviteOnly)]
    [InlineData(SignUpMode.AdminCreated)]
    public async Task WithoutInvitation_IsRefusedUnlessOpen(object mode)
    {
        await ChooseAsync((SignUpMode)mode);

        await AssertAccessRefusedAsync("", SignUpError.InviteNeeded);
    }

    [Fact]
    public async Task OpenSignUp_WithoutACompleteLegalPage_IsRefused()
    {
        await _legalPage!.SaveAsync(s_completeLegal with { PostalAddress = "" }, TestEnd);

        await AssertAccessRefusedAsync("", SignUpError.InviteNeeded);
    }

    [Theory]
    [InlineData("something")]
    [InlineData("0000-0000-0000-0000")]
    public async Task UnknownInvitation_IsRefusedInEveryStep(string code)
    {
        await AssertAccessRefusedAsync(code, SignUpError.InvalidInvite);
    }

    [Fact]
    public async Task Invitation_NeedsNoApprovalAndIsNotCounted()
    {
        await _policy!.SaveAsync(new SignUpSettings(SignUpMode.Open, NeedsApproval: true, MinimumAge: 16), TestEnd);

        for (int number = 1; number <= 6; number++)
        {
            string code = await InviteAsync(username: null);
            (SignUpError error, CompletedSignUp? completed) =
                await CompleteAsync(await FillInAsync($"user{number}", code));

            Assert.Equal(SignUpError.None, error);
            Assert.False(completed!.IsWaiting);
        }
    }

    [Fact]
    public async Task AccountCreatedByANodeAdmin_KeepsItsUsername()
    {
        await ChooseAsync(SignUpMode.AdminCreated);
        string code = await InviteAsync("Anna");

        (_, SignUpState? state) =
            await _signUp!.StartAsync(new StartSignUpRequest(code), isEncrypted: false, TestEnd);
        Assert.Equal("Anna", state!.Username);

        (SignUpError error, _) = await CompleteAsync(await FillInAsync("someone-else", code));

        Assert.Equal(SignUpError.None, error);
        await _test.FindIdAsync("Anna", TestEnd);
    }

    [Fact]
    public async Task InvitationWithoutUsername_WhenNodeAdminsCreateTheAccounts_IsRefused()
    {
        string code = await InviteAsync(username: null);
        await ChooseAsync(SignUpMode.AdminCreated);

        await AssertAccessRefusedAsync(code, SignUpError.InvalidInvite);
    }

    [Theory]
    [InlineData("a b", SignUpError.InvalidUsername)]
    [InlineData("ADMIN", SignUpError.UsernameTaken)]
    public async Task Prepare_WithAWrongUsername_IsRefused(string username, object error)
    {
        (SignUpError actual, _) = await PrepareAsync(username);

        Assert.Equal(error, actual);
    }

    [Fact]
    public async Task Complete_WithAWrongEntry_IsRefused()
    {
        CompleteSignUpRequest request = await FillInAsync("anna");
        byte[] foreignTicket = [.. request.Ticket];
        foreignTicket[^1] ^= 1;

        Assert.Equal(SignUpError.InvalidUsername, await FailAsync(request with { Username = "a b" }));
        Assert.Equal(SignUpError.UsernameTaken, await FailAsync(request with { Username = "admin" }));
        Assert.Equal(SignUpError.InvalidPassword, await FailAsync(request with { Password = "too short" }));
        Assert.Equal(SignUpError.AgeNotConfirmed, await FailAsync(request with { ConfirmsAge = false }));
        Assert.Equal(SignUpError.RulesNotAccepted, await FailAsync(request with { AcceptsRules = false }));
        Assert.Equal(SignUpError.AuthenticatorExpired, await FailAsync(request with { Ticket = foreignTicket }));
        Assert.Equal(SignUpError.AuthenticatorExpired, await FailAsync(request with { Ticket = [] }));
        Assert.Equal(SignUpError.WrongAuthenticatorCode, await FailAsync(request with { AuthenticatorCode = "12" }));
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM accounts", TestEnd));
    }

    [Fact]
    public async Task Complete_AfterHalfAnHour_NeedsANewAuthenticator()
    {
        CompleteSignUpRequest request = await FillInAsync("anna");

        _test.Clock.Now += TimeSpan.FromMinutes(30);

        Assert.Equal(SignUpError.AuthenticatorExpired, await FailAsync(request));
    }

    [Fact]
    public async Task Complete_WithoutRules_NeedsNoConsentToThem()
    {
        await _legalPage!.SaveAsync(s_completeLegal with { Rules = "" }, TestEnd);
        string code = await InviteAsync(username: null);
        CompleteSignUpRequest request = await FillInAsync("anna", code) with { AcceptsRules = false };

        Assert.Equal(SignUpError.None, (await CompleteAsync(request)).Error);
    }

    [Fact]
    public async Task OpenSignUp_FromOneAddress_IsLimitedToFiveAccountsPerHour()
    {
        for (int number = 1; number <= 5; number++)
        {
            Assert.Equal(SignUpError.None, (await CompleteAsync(await FillInAsync($"user{number}"))).Error);
        }

        Assert.Equal(SignUpError.TooManyTries, await FailAsync(await FillInAsync("user6")));

        _test.Clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(SignUpError.None, (await CompleteAsync(await FillInAsync("user6"))).Error);
    }

    [Fact]
    public async Task Prepare_FromOneAddress_IsLimited()
    {
        for (int number = 1; number <= 30; number++)
        {
            Assert.Equal(SignUpError.None, (await PrepareAsync("anna")).Error);
        }

        Assert.Equal(SignUpError.TooManyTries, (await PrepareAsync("anna")).Error);
    }

    [Fact]
    public void DefaultSettings_AreTheDocumentedOnes()
    {
        Assert.Equal(
            new SignUpSettings(SignUpMode.InviteOnly, NeedsApproval: false, MinimumAge: 16),
            SignUpSettings.Default);
    }

    [Fact]
    public async Task Policy_IsReadAgainAfterARestart()
    {
        var chosen = new SignUpSettings(SignUpMode.AdminCreated, NeedsApproval: true, MinimumAge: 18);
        await _policy!.SaveAsync(chosen, TestEnd);

        var restarted = new SignUpPolicy(_test.Database);
        Assert.Equal(SignUpSettings.Default, restarted.Current);
        await restarted.LoadAsync(TestEnd);

        Assert.Equal(chosen, restarted.Current);
    }

    private Task ChooseAsync(SignUpMode mode)
    {
        return _policy!.SaveAsync(new SignUpSettings(mode, NeedsApproval: false, MinimumAge: 16), TestEnd);
    }

    private async Task<string> InviteAsync(string? username)
    {
        AccountId nodeAdmin = await _test.FindIdAsync("Admin", TestEnd);
        (_, OneTimeCode? code) =
            await _test.Administration.CreateInviteAsync(nodeAdmin, username, email: null, TestEnd);
        return code!.Reveal();
    }

    private Task<(SignUpError Error, PreparedSignUp? Prepared)> PrepareAsync(string username, string inviteCode = "")
    {
        return _signUp!.PrepareAsync(new PrepareSignUpRequest(inviteCode, username), s_address, TestEnd);
    }

    private async Task<CompleteSignUpRequest> FillInAsync(string username, string inviteCode = "")
    {
        (SignUpError error, PreparedSignUp? prepared) = await PrepareAsync(username, inviteCode);
        Assert.Equal(SignUpError.None, error);

        var app = new Totp(Base32Encoding.ToBytes(prepared!.Authenticator.Secret));
        return new CompleteSignUpRequest(
            inviteCode,
            username,
            TestAccounts.Password,
            ConfirmsAge: true,
            AcceptsRules: true,
            prepared.Ticket,
            app.ComputeTotp(_test.Clock.Now.UtcDateTime));
    }

    private Task<(SignUpError Error, CompletedSignUp? Completed)> CompleteAsync(CompleteSignUpRequest request)
    {
        return _signUp!.CompleteAsync(request, s_address, TestEnd);
    }

    private async Task<SignUpError> FailAsync(CompleteSignUpRequest request)
    {
        (SignUpError error, CompletedSignUp? completed) = await CompleteAsync(request);
        Assert.Null(completed);
        return error;
    }

    private async Task AssertAccessRefusedAsync(string inviteCode, SignUpError expected)
    {
        (SignUpError start, _) =
            await _signUp!.StartAsync(new StartSignUpRequest(inviteCode), isEncrypted: true, TestEnd);
        (SignUpError prepare, _) = await PrepareAsync("anna", inviteCode);
        SignUpError complete = await FailAsync(new CompleteSignUpRequest(
            inviteCode, "anna", TestAccounts.Password, ConfirmsAge: true, AcceptsRules: true, [], "000000"));

        Assert.Equal([expected, expected, expected], [start, prepare, complete]);
    }
}
