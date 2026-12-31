using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Login;

public sealed class ChangeUsernameTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private OwnAccount? _account;
    private Session? _anna;
    private Session? _bert;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _anna = await _test.StartSessionAsync(await _test.SignUpAsync("anna", TestEnd), TestEnd);
        _bert = await _test.StartSessionAsync(await _test.SignUpAsync("bert", TestEnd), TestEnd);
        _account = _test.CreateOwnAccount();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Change_KeepsTheAccountAndItsDevices()
    {
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "clara"));

        Assert.Equal(_anna!.Account, await _test.FindIdAsync("clara", TestEnd));
        Assert.Single((await _account!.ReadAsync(_anna, TestEnd)).Sessions);
    }

    [Theory]
    [InlineData("a", LoginError.InvalidUsername)]
    [InlineData("anna b", LoginError.InvalidUsername)]
    [InlineData("BERT", LoginError.UsernameTaken)]
    public async Task Change_ToANameThatIsNotPossible_IsRefused(string username, object error)
    {
        Assert.Equal(error, await ChangeAsync(_anna!, username));

        Assert.Equal("anna", await ReadUsernameAsync(_anna!));
        Assert.Equal(0L, await CountReservedAsync());
    }

    [Fact]
    public async Task Change_WithAWrongCode_IsRefused()
    {
        var request = new ChangeUsernameRequest("clara", "000000");

        LoginProblem problem = await _account!.ChangeUsernameAsync(_anna!, request, TestEnd);

        Assert.Equal(LoginError.WrongCode, problem.Error);
        Assert.Equal("anna", await ReadUsernameAsync(_anna!));
    }

    [Fact]
    public async Task OldName_StaysReservedForSixMonths()
    {
        await ChangeAsync(_anna!, "clara");

        _test.Clock.Now += Usernames.ReservationTime - TimeSpan.FromDays(1);
        Assert.False(await _test.Accounts.IsUsernameFreeAsync("ANNA", TestEnd));
        Assert.Equal(SignUpResult.UsernameTaken, await SignUpAsync("anna"));
        Assert.Equal(LoginError.UsernameTaken, await ChangeAsync(_bert!, "anna"));

        _test.Clock.Now += TimeSpan.FromDays(1);
        Assert.Equal(LoginError.None, await ChangeAsync(_bert!, "anna"));
    }

    [Fact]
    public async Task OldName_CanBeTakenBackByItsOwner()
    {
        await ChangeAsync(_anna!, "clara");
        _test.Clock.Now += Usernames.ChangePause;

        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "anna"));

        Assert.False(await _test.Accounts.IsUsernameFreeAsync("clara", TestEnd));
        Assert.Equal(1L, await CountReservedAsync());
    }

    [Fact]
    public async Task NameWithOtherCapitalLetters_IsStillTheSameName()
    {
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "Anna"));

        Assert.Equal("Anna", await ReadUsernameAsync(_anna!));
        Assert.Equal(0L, await CountReservedAsync());
    }

    [Fact]
    public async Task NameOfAnInvitation_CannotBeTaken()
    {
        AccountId admin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        await _test.Administration.CreateInviteAsync(admin, "clara", email: null, TestEnd);

        Assert.Equal(LoginError.UsernameTaken, await ChangeAsync(_anna!, "clara"));
    }

    [Fact]
    public async Task Change_TwiceWithinAMonth_IsRefused()
    {
        Assert.Null(await ReadNextChangeAsync());
        await ChangeAsync(_anna!, "clara");
        DateTimeOffset changedAt = _test.Clock.Now;
        Assert.Equal((changedAt + Usernames.ChangePause).ToUnixTimeMilliseconds(), await ReadNextChangeAsync());

        _test.Clock.Now = changedAt + Usernames.ChangePause - TimeSpan.FromHours(1);
        Assert.Equal(LoginError.TooManyUsernames, await ChangeAsync(_anna!, "dora"));
        Assert.Equal(LoginError.TooManyUsernames, await ChangeAsync(_anna!, "anna"));
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "Clara"));

        _test.Clock.Now = changedAt + Usernames.ChangePause;
        Assert.Null(await ReadNextChangeAsync());
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "dora"));
        Assert.Equal(LoginError.TooManyUsernames, await ChangeAsync(_anna!, "emma"));
    }

    [Fact]
    public async Task Change_EveryMonth_KeepsAllNamesOfTheLastSixMonths()
    {
        foreach (string username in (string[])["name1", "name2", "name3", "name4", "name5", "name6"])
        {
            Assert.Equal(LoginError.None, await ChangeAsync(_anna!, username));
            _test.Clock.Now += Usernames.ChangePause;
        }

        // The first name, "anna", was given up just over 6 months ago.
        Assert.True(await _test.Accounts.IsUsernameFreeAsync("anna", TestEnd));
        Assert.False(await _test.Accounts.IsUsernameFreeAsync("name1", TestEnd));
        Assert.False(await _test.Accounts.IsUsernameFreeAsync("name5", TestEnd));
    }

    [Fact]
    public async Task ExpiredReservations_AreDeleted()
    {
        await ChangeAsync(_anna!, "clara");
        _test.Clock.Now += Usernames.ReservationTime;

        await _test.CleanUpUntilAsync("SELECT COUNT(*) = 0 FROM reserved_usernames", TestEnd);
    }

    private async Task<LoginError> ChangeAsync(Session session, string username)
    {
        var request = new ChangeUsernameRequest(username, _test.ShowNextCode());
        return (await _account!.ChangeUsernameAsync(session, request, TestEnd)).Error;
    }

    private async Task<long?> ReadNextChangeAsync()
    {
        return (await _account!.ReadAsync(_anna!, TestEnd)).NextUsernameChange;
    }

    private async Task<string> ReadUsernameAsync(Session session)
    {
        return await _test.Database.ReadAsync(
            connection => AccountStore.ReadUsername(connection, session.Account),
            TestEnd);
    }

    private async Task<SignUpResult> SignUpAsync(string username)
    {
        return await _test.Accounts.SignUpAsync(_test.NewAccount(username), isWaiting: false, TestEnd);
    }

    private async Task<long> CountReservedAsync()
    {
        return (long)await _test.ReadAsync("SELECT COUNT(*) FROM reserved_usernames", TestEnd);
    }
}
