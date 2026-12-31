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
    public async Task OldName_StaysReservedForNinetyDays()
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
    public async Task Change_VeryOften_IsRefusedUntilAReservationEnds()
    {
        foreach (string username in (string[])["name1", "name2", "name3", "name4", "name5"])
        {
            Assert.Equal(LoginError.None, await ChangeAsync(_anna!, username));
        }

        Assert.Equal(LoginError.TooManyUsernames, await ChangeAsync(_anna!, "name6"));
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "name2"));
        Assert.Equal(LoginError.TooManyUsernames, await ChangeAsync(_anna!, "name6"));

        _test.Clock.Now += Usernames.ReservationTime;
        Assert.Equal(LoginError.None, await ChangeAsync(_anna!, "name6"));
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
