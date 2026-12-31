using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Mail;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Login;

public sealed class OwnEmailTests : IAsyncLifetime
{
    private const string Address = "anna@example.org";

    private readonly TestAccounts _test = new();
    private readonly TestMailServer _server = new();
    private OwnEmail? _email;
    private Session? _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.SetUpMailAsync(_server.Port, username: "", password: "", MailEncryption.None, TestEnd);
        _email = new OwnEmail(_test.Database, _test.SecondFactor, _test.Mail, _test.Keys, _test.Clock);
        _anna = await _test.StartSessionAsync(await _test.SignUpAsync("anna", TestEnd), TestEnd);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        await _test.DisposeAsync();
    }

    [Fact]
    public async Task Address_IsOnlyStoredOnceItIsConfirmed()
    {
        PreparedEmail prepared = await PrepareAsync();
        Assert.Null(await ReadEmailAsync());

        LoginProblem problem = await ConfirmAsync(_anna!, prepared, _server.FindCode());

        Assert.Equal(LoginProblem.None, problem);
        Assert.Equal(Address, await ReadEmailAsync());
    }

    [Fact]
    public async Task Confirm_WithAWrongOrOldCode_IsRefused()
    {
        PreparedEmail prepared = await PrepareAsync();

        Assert.Equal(
            LoginError.WrongEmailCode,
            (await ConfirmAsync(_anna!, prepared, OneTimeCode.Create().Reveal())).Error);
        Assert.Equal(LoginError.WrongEmailCode, (await ConfirmAsync(_anna!, prepared, "")).Error);
        Assert.Equal(
            LoginError.WrongEmailCode,
            (await ConfirmAsync(_anna!, new PreparedEmail([1]), _server.FindCode())).Error);

        _test.Clock.Now += TimeSpan.FromMinutes(30);
        Assert.Equal(LoginError.WrongEmailCode, (await ConfirmAsync(_anna!, prepared, _server.FindCode())).Error);
        Assert.Null(await ReadEmailAsync());
    }

    [Fact]
    public async Task Confirm_ByAnotherAccount_IsRefused()
    {
        Session bert = await _test.StartSessionAsync(await _test.SignUpAsync("bert", TestEnd), TestEnd);
        PreparedEmail prepared = await PrepareAsync();

        Assert.Equal(LoginError.WrongEmailCode, (await ConfirmAsync(bert, prepared, _server.FindCode())).Error);
    }

    [Fact]
    public async Task Prepare_WithAWrongAddressOrSecondFactor_SendsNothing()
    {
        Assert.Equal(LoginError.InvalidEmail, await TryPrepareAsync("anna", _test.ShowCode()));
        Assert.Equal(LoginError.WrongCode, await TryPrepareAsync(Address, "000000"));

        Assert.Empty(_server.Messages);
    }

    [Fact]
    public async Task Prepare_WhenTheEmailCannotBeSent_SaysSo()
    {
        Assert.Equal(LoginError.EmailNotSent, await TryPrepareAsync("nobody@example.org", _test.ShowCode()));

        await _test.Mail.RemoveAsync(TestEnd);
        Assert.Equal(LoginError.EmailNotSent, await TryPrepareAsync(Address, _test.ShowNextCode()));
    }

    [Fact]
    public async Task Prepare_VeryOften_HasToWait()
    {
        for (int count = 0; count < 6; count++)
        {
            Assert.Equal(LoginError.None, await TryPrepareAsync(Address, _test.ShowNextCode()));
        }

        Assert.Equal(LoginError.TooManyTries, await TryPrepareAsync(Address, _test.ShowNextCode()));
        Assert.Equal(6, _server.Messages.Count);
    }

    [Fact]
    public async Task Prepare_WithTheAddressOfAnotherAccount_OnlyTellsItsOwner()
    {
        await GiveAddressToBertAsync();

        // Anna gets the same answer as for a free address. Only the email tells the truth.
        await PrepareAsync();

        Assert.Contains("already in use", Assert.Single(_server.Messages), StringComparison.Ordinal);
        Assert.Null(await ReadEmailAsync());
    }

    [Fact]
    public async Task Confirm_WhenAnotherAccountWasFaster_IsRefused()
    {
        PreparedEmail prepared = await PrepareAsync();
        await GiveAddressToBertAsync();

        Assert.Equal(LoginError.EmailTaken, (await ConfirmAsync(_anna!, prepared, _server.FindCode())).Error);
        Assert.Null(await ReadEmailAsync());
    }

    [Fact]
    public async Task OwnAddress_CanBeConfirmedAgain()
    {
        await ConfirmAsync(_anna!, await PrepareAsync(), _server.FindCode());
        await _test.RunAsync("UPDATE accounts SET email = 'ANNA@example.org' WHERE email IS NOT NULL", TestEnd);

        Assert.Equal(LoginError.None, await TryPrepareAsync(Address, _test.ShowNextCode()));

        Assert.DoesNotContain("already in use", _server.Messages[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_NeedsTheSecondFactor()
    {
        await ConfirmAsync(_anna!, await PrepareAsync(), _server.FindCode());

        LoginProblem refused = await _email!.RemoveAsync(_anna!, new RemoveEmailRequest("000000"), TestEnd);
        Assert.Equal(LoginError.WrongCode, refused.Error);
        Assert.Equal(Address, await ReadEmailAsync());

        await _email.RemoveAsync(_anna!, new RemoveEmailRequest(_test.ShowNextCode()), TestEnd);
        Assert.Null(await ReadEmailAsync());
    }

    private async Task<PreparedEmail> PrepareAsync()
    {
        (LoginProblem problem, PreparedEmail? prepared) =
            await _email!.PrepareAsync(_anna!, new AddEmailRequest(Address, _test.ShowCode()), TestEnd);
        Assert.Equal(LoginProblem.None, problem);
        return prepared!;
    }

    /// <summary>In other capital letters, which count as the same address.</summary>
    private async Task GiveAddressToBertAsync()
    {
        AccountId bert = await _test.SignUpAsync("bert", TestEnd);
        await _test.Database.WriteAsync(
            connection => AccountEmailStore.Write(connection, bert, "Anna@Example.org"),
            TestEnd);
    }

    private async Task<LoginError> TryPrepareAsync(string address, string code)
    {
        return (await _email!.PrepareAsync(_anna!, new AddEmailRequest(address, code), TestEnd)).Problem.Error;
    }

    private Task<LoginProblem> ConfirmAsync(Session session, PreparedEmail prepared, string code)
    {
        return _email!.ConfirmAsync(session, new ConfirmEmailRequest(prepared.Ticket, code), TestEnd);
    }

    private async Task<string?> ReadEmailAsync()
    {
        return await _test.Database.ReadAsync(
            connection => AccountEmailStore.Read(connection, _anna!.Account),
            TestEnd);
    }
}
