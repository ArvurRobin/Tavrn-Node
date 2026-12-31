using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class AccountCareTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private AccountId _nodeAdmin;
    private AccountId _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        _anna = await _test.SignUpAsync("anna", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData("", "Admin,anna,an_x")]
    [InlineData("AN", "anna,an_x")]
    [InlineData("an_", "an_x")]
    [InlineData("annabel", "")]
    [InlineData("%", "")]
    public async Task Search_FindsAccountsWhoseNameBeginsWithTheWord(string word, string expected)
    {
        await _test.SignUpAsync("an_x", TestEnd);
        await _test.Accounts.SignUpAsync(_test.NewAccount("anwaiting"), isWaiting: true, TestEnd);

        (IReadOnlyList<AccountSummary> accounts, bool hasMore) = await _test.Care.SearchAsync(word, TestEnd);

        string[] names = expected == "" ? [] : expected.Split(',');
        Assert.Equal(names.Order(StringComparer.Ordinal), accounts.Select(account => account.Username).Order(
            StringComparer.Ordinal));
        Assert.False(hasMore);
    }

    [Fact]
    public async Task Search_ShowsAtMostFiftyAccountsAndUsesTheIndex()
    {
        await _test.RunAsync(
            """
            WITH RECURSIVE numbers (number) AS (SELECT 1 UNION ALL SELECT number + 1 FROM numbers WHERE number < 60)
            INSERT INTO accounts (account_id, username, is_node_admin, created_at)
            SELECT number, 'person' || number, 0, 0 FROM numbers
            """,
            TestEnd);

        (IReadOnlyList<AccountSummary> accounts, bool hasMore) = await _test.Care.SearchAsync("person", TestEnd);

        Assert.Equal(50, accounts.Count);
        Assert.True(hasMore);
        Assert.Contains("USING INDEX", await _test.ExplainAsync(AccountCareStore.SearchSql, TestEnd));
    }

    [Fact]
    public async Task Suspend_EndsAllSessionsOfThisAccountOnly()
    {
        await _test.StartSessionAsync(_anna, TestEnd);
        await _test.StartSessionAsync(_anna, TestEnd);
        await _test.StartSessionAsync(_nodeAdmin, TestEnd);

        Assert.Equal(AccountActionError.None, await SuspendAsync(_nodeAdmin, _anna, " Spam\r\nagain "));

        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM sessions", TestEnd));
        AccountSummary shown = await FindAsync("anna");
        Assert.Equal("Spam\nagain", shown.SuspensionReason);
        Assert.Equal(_test.Clock.Now.ToUnixTimeMilliseconds(), shown.SuspendedAt);
        Assert.Equal(AccountActionError.NotFound, await SuspendAsync(_nodeAdmin, _anna, "Twice"));
    }

    [Fact]
    public async Task LiftSuspension_DeletesTheReason()
    {
        await SuspendAsync(_nodeAdmin, _anna, "Spam");

        Assert.Equal(AccountActionError.None, await _test.Care.LiftSuspensionAsync(_nodeAdmin, _anna, TestEnd));

        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(suspension_reason) FROM accounts", TestEnd));
        Assert.Equal(AccountActionError.NotFound, await _test.Care.LiftSuspensionAsync(_nodeAdmin, _anna, TestEnd));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n ")]
    [InlineData("bell \a")]
    public async Task Suspend_WithoutAProperReason_IsRefused(string reason)
    {
        Assert.Equal(AccountActionError.InvalidReason, await SuspendAsync(_nodeAdmin, _anna, reason));
        Assert.Equal(AccountActionError.InvalidReason, await SuspendAsync(_nodeAdmin, _anna, new string('x', 501)));
        Assert.Null((await FindAsync("anna")).SuspendedAt);
    }

    [Fact]
    public async Task ResetLogin_MakesTheOldLoginWorthless()
    {
        await _test.StartSessionAsync(_anna, TestEnd);

        ResetResult result = await ResetAsync(_nodeAdmin, _anna);

        Assert.Equal(AccountActionError.None, result.Error);
        Assert.Equal(new AccountOwner(_anna, "anna", Email: null), result.Owner);
        Assert.False((await FindAsync("anna")).HasLogin);
        Assert.Equal(0L, await CountForAnnaAsync("authenticators"));
        Assert.Equal(0L, await CountForAnnaAsync("backup_codes"));
        Assert.Equal(0L, await CountForAnnaAsync("sessions"));
        Assert.True((await FindAsync("Admin")).HasLogin);
    }

    [Fact]
    public async Task ResetLogin_Again_ReplacesTheEarlierCode()
    {
        OneTimeCode first = (await ResetAsync(_nodeAdmin, _anna)).Code!;
        OneTimeCode second = (await ResetAsync(_nodeAdmin, _anna)).Code!;

        Assert.Null(await FindResetAsync(first));
        Assert.Equal(_anna, (await FindResetAsync(second))!.Id);
        _test.Clock.Now += AccountCare.ResetLifetime;
        Assert.Null(await FindResetAsync(second));
    }

    [Fact]
    public async Task ResetLogin_WithAWrongCode_ChangesNothingAndSoonHasToWait()
    {
        for (int count = 0; count < 5; count++)
        {
            ResetResult wrong = await _test.Care.ResetLoginAsync(_nodeAdmin, _anna, "000000", TestEnd);
            Assert.Equal(AccountActionError.WrongCode, wrong.Error);
        }

        ResetResult early = await _test.Care.ResetLoginAsync(_nodeAdmin, _anna, _test.ShowCode(), TestEnd);
        Assert.Equal(AccountActionError.TooManyTries, early.Error);
        Assert.Equal(TimeSpan.FromSeconds(30), early.Wait);
        Assert.True((await FindAsync("anna")).HasLogin);
    }

    [Fact]
    public async Task EveryAction_OnTheOwnAccount_IsRefused()
    {
        Assert.Equal(AccountActionError.OwnAccount, await SuspendAsync(_nodeAdmin, _nodeAdmin, "Holiday"));
        Assert.Equal(AccountActionError.OwnAccount, (await ResetAsync(_nodeAdmin, _nodeAdmin)).Error);
    }

    [Fact]
    public async Task EveryAction_OnAMissingOrWaitingAccount_IsNotFound()
    {
        await _test.Accounts.SignUpAsync(_test.NewAccount("bert"), isWaiting: true, TestEnd);
        AccountId waiting = await _test.FindIdAsync("bert", TestEnd);

        foreach (AccountId account in (AccountId[])[waiting, new AccountId(1)])
        {
            Assert.Equal(AccountActionError.NotFound, await SuspendAsync(_nodeAdmin, account, "Spam"));
            Assert.Equal(
                AccountActionError.NotFound,
                await _test.Care.LiftSuspensionAsync(_nodeAdmin, account, TestEnd));
            Assert.Equal(AccountActionError.NotFound, (await ResetAsync(_nodeAdmin, account)).Error);
        }
    }

    [Fact]
    public async Task EveryAction_BySomeoneElseThanANodeAdmin_IsRefused()
    {
        AccountId bert = await _test.SignUpAsync("bert", TestEnd);

        await AssertRefusedAsync(_anna, bert);
    }

    [Fact]
    public async Task TwoNodeAdmins_CannotLockEachOtherOut()
    {
        await _test.RunAsync("UPDATE accounts SET is_node_admin = 1", TestEnd);

        AccountActionError[] errors = await Task.WhenAll(
            SuspendAsync(_nodeAdmin, _anna, "First"),
            SuspendAsync(_anna, _nodeAdmin, "Second"));

        Assert.Single(errors, AccountActionError.None);
        Assert.Single(errors, AccountActionError.NotAllowed);
    }

    [Fact]
    public async Task NodeAdminWhoseLoginWasReset_CanDoNothingAnyMore()
    {
        AccountId bert = await _test.SignUpAsync("bert", TestEnd);
        await _test.RunAsync("UPDATE accounts SET is_node_admin = 1 WHERE username = 'anna'", TestEnd);

        Assert.Equal(AccountActionError.None, (await ResetAsync(_nodeAdmin, _anna)).Error);

        Assert.Equal(AccountActionError.NotAllowed, await SuspendAsync(_anna, bert, "Spam"));
        Assert.True(await _test.Accounts.HasNodeAdminAsync(TestEnd));
    }

    private async Task AssertRefusedAsync(AccountId user, AccountId target)
    {
        Assert.Equal(AccountActionError.NotAllowed, await SuspendAsync(user, target, "Spam"));
        Assert.Equal(AccountActionError.NotAllowed, await _test.Care.LiftSuspensionAsync(user, target, TestEnd));
        Assert.Equal(AccountActionError.NotAllowed, (await ResetAsync(user, target)).Error);
    }

    private Task<AccountActionError> SuspendAsync(AccountId nodeAdmin, AccountId account, string reason)
    {
        return _test.Care.SuspendAsync(nodeAdmin, account, reason, TestEnd);
    }

    private Task<ResetResult> ResetAsync(AccountId nodeAdmin, AccountId account)
    {
        return _test.Care.ResetLoginAsync(nodeAdmin, account, _test.ShowNextCode(), TestEnd);
    }

    private async Task<AccountOwner?> FindResetAsync(OneTimeCode code)
    {
        long now = _test.Clock.Now.ToUnixTimeMilliseconds();
        return await _test.Database.ReadAsync(
            connection => AccountCareStore.FindReset(connection, code.Hash(), now),
            TestEnd);
    }

    private async Task<AccountSummary> FindAsync(string username)
    {
        return Assert.Single((await _test.Care.SearchAsync(username, TestEnd)).Accounts);
    }

    private async Task<object> CountForAnnaAsync(string table)
    {
        return await _test.ReadAsync($"SELECT COUNT(*) FROM {table} WHERE account_id = {_anna}", TestEnd);
    }
}
