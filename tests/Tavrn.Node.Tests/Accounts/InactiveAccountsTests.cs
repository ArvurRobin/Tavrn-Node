using Tavrn.Node.Accounts;
using Tavrn.Node.Mail;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class InactiveAccountsTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private DateTimeOffset _start;
    private AccountId _nodeAdmin;
    private AccountId _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _start = _test.Clock.Now;
        _nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        _anna = await _test.SignUpAsync("anna", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task UnusedAccount_IsArchivedAfterTwoYearsAndAWarning()
    {
        await using var mailServer = new TestMailServer();
        await SetUpMailAsync(mailServer);

        _test.Clock.Now = _start.AddMonths(24) - InactiveAccounts.Notice - TimeSpan.FromDays(1);
        await WarnAsync();
        Assert.Empty(mailServer.Messages);

        _test.Clock.Now += TimeSpan.FromDays(1);
        await WarnAsync();
        await WarnAsync();
        string warning = Assert.Single(mailServer.Messages);
        Assert.Contains("https://chat.example.org/login/", warning, StringComparison.Ordinal);
        Assert.Contains("Hello anna", warning, StringComparison.Ordinal);

        Assert.Equal(0, await ArchiveAsync());
        _test.Clock.Now += InactiveAccounts.Notice;
        Assert.Equal(1, await ArchiveAsync());
        Assert.Equal(0, await ArchiveAsync());
        Assert.Equal(
            "anna",
            await _test.ReadAsync("SELECT group_concat(username) FROM accounts WHERE deleted_at > 0", TestEnd));
    }

    [Fact]
    public async Task AccountUsedAfterTheWarning_Stays()
    {
        _test.Clock.Now = _start.AddMonths(24);
        await WarnAsync();

        await _test.StartSessionAsync(_anna, TestEnd);
        _test.Clock.Now += InactiveAccounts.Notice;

        Assert.Equal(0, await ArchiveAsync());
        Assert.Equal(
            0L,
            await _test.ReadAsync("SELECT COUNT(warned_at) FROM accounts WHERE username = 'anna'", TestEnd));
    }

    [Fact]
    public async Task NodeThatWasOffForYears_StillWarnsFirst()
    {
        _test.Clock.Now = _start.AddMonths(60);

        Assert.Equal(0, await ArchiveAsync());
        await WarnAsync();
        Assert.Equal(0, await ArchiveAsync());

        _test.Clock.Now += InactiveAccounts.Notice;
        Assert.Equal(1, await ArchiveAsync());
    }

    [Fact]
    public async Task EmailThatCannotBeSentNow_IsTriedAgainBeforeAnythingIsDeleted()
    {
        var mailServer = new TestMailServer();
        await SetUpMailAsync(mailServer);
        await mailServer.DisposeAsync();

        _test.Clock.Now = _start.AddMonths(24);
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;

        Assert.Equal(0, await ArchiveAsync());
        Assert.Equal(
            0L,
            await _test.ReadAsync("SELECT COUNT(warned_at) FROM accounts WHERE username = 'anna'", TestEnd));
    }

    [Fact]
    public async Task AllNodeAdminsInactive_KeepsOneOfThem()
    {
        await _test.RunAsync("UPDATE accounts SET is_node_admin = 1", TestEnd);
        _test.Clock.Now = _start.AddMonths(24);
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;

        Assert.Equal(1, await ArchiveAsync());
        Assert.Equal(1L, await _test.ReadAsync("SELECT COUNT(*) FROM accounts WHERE deleted_at IS NULL", TestEnd));
    }

    [Fact]
    public async Task RestoredAccount_IsNotDeletedAgainAtOnce()
    {
        _test.Clock.Now = _start.AddMonths(24);
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;
        Assert.Equal(1, await ArchiveAsync());

        Assert.Equal(AccountActionError.None, await _test.Care.RestoreAsync(_nodeAdmin, _anna, TestEnd));
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;

        Assert.Equal(0, await ArchiveAsync());
    }

    [Fact]
    public async Task ShorterTime_WarnsEveryoneAgainFirst()
    {
        _test.Clock.Now = _start.AddMonths(24) - InactiveAccounts.Notice;
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;

        await _test.InactiveAccounts.SaveMonthsAsync(6, TestEnd);

        Assert.Equal(0, await ArchiveAsync());
        await WarnAsync();
        _test.Clock.Now += InactiveAccounts.Notice;
        Assert.Equal(1, await ArchiveAsync());
    }

    [Theory]
    [InlineData(AccountDeletionStore.ListArchivedSql)]
    [InlineData(AccountDeletionStore.ListToWarnSql)]
    [InlineData(AccountDeletionStore.ListUnusedSql)]
    public async Task DailySearches_UseAnIndex(string sql)
    {
        Assert.Contains("INDEX accounts_by_", await _test.ExplainAsync(sql, TestEnd), StringComparison.Ordinal);
    }

    private async Task SetUpMailAsync(TestMailServer server)
    {
        await _test.RunAsync("UPDATE accounts SET email = 'anna@example.org' WHERE username = 'anna'", TestEnd);
        await _test.SetUpMailAsync(
            server.Port,
            TestMailServer.Username,
            TestMailServer.Password,
            MailEncryption.None,
            TestEnd);
    }

    private Task WarnAsync()
    {
        return _test.InactiveAccounts.WarnAsync(TestEnd);
    }

    private async Task<int> ArchiveAsync()
    {
        return await _test.Database.WriteAsync(
            connection => InactiveAccounts.Archive(connection, _test.Clock.Now),
            TestEnd);
    }
}
