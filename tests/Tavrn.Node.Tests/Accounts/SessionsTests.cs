using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class SessionsTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private AccountId _account;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        await _test.Accounts.TryCreateFirstNodeAdminAsync(_test.NewAccount("Admin"), serverName: null, TestEnd);
        _account = await _test.FindIdAsync("Admin", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Find_WithAnUnknownKey_FindsNothing()
    {
        await StartAsync("Phone");

        Assert.Null((await _test.Sessions.FindAsync(SessionKey.Create(), TestEnd)).Session);
    }

    [Fact]
    public async Task Session_UsedNowAndThen_StaysAndEndsAfterNinetyDaysWithoutUse()
    {
        SessionKey key = await StartAsync("Phone");

        _test.Clock.Now += Sessions.Lifetime - TimeSpan.FromMinutes(1);
        Assert.True((await _test.Sessions.FindAsync(key, TestEnd)).IsRenewed);
        Assert.False((await _test.Sessions.FindAsync(key, TestEnd)).IsRenewed);

        _test.Clock.Now += Sessions.Lifetime - TimeSpan.FromMinutes(1);
        Assert.NotNull((await _test.Sessions.FindAsync(key, TestEnd)).Session);

        _test.Clock.Now += Sessions.Lifetime;
        Assert.Null((await _test.Sessions.FindAsync(key, TestEnd)).Session);
        Assert.Empty(await _test.Sessions.ListAsync(_account, TestEnd));
    }

    [Fact]
    public async Task ExpiredEntryCleaner_DeletesOnlySessionsWithoutUse()
    {
        await StartAsync("Old");
        _test.Clock.Now += Sessions.Lifetime;
        await StartAsync("New");

        await _test.CleanUpUntilAsync("SELECT COUNT(*) FROM sessions", TestEnd);

        Assert.Equal("New", await _test.ReadAsync("SELECT group_concat(device_name) FROM sessions", TestEnd));
    }

    [Fact]
    public async Task Start_OnVeryManyDevices_EndsTheOneUnusedForLongest()
    {
        SessionKey first = await StartAsync("First");
        _test.Clock.Now += TimeSpan.FromMinutes(1);
        SessionKey second = await StartAsync("Second");
        for (int count = 0; count < 49; count++)
        {
            _test.Clock.Now += TimeSpan.FromMinutes(1);
            await StartAsync("More");
        }

        Assert.Null((await _test.Sessions.FindAsync(first, TestEnd)).Session);
        Assert.NotNull((await _test.Sessions.FindAsync(second, TestEnd)).Session);
        Assert.Equal(50, (await _test.Sessions.ListAsync(_account, TestEnd)).Count);
    }

    [Theory]
    [InlineData("  Firefox on Linux\n", "Firefox on Linux")]
    [InlineData("\t", "Unknown device")]
    public async Task Start_TidiesTheNameOfTheDevice(string entered, string shown)
    {
        await StartAsync(entered);

        Assert.Equal(shown, (await _test.Sessions.ListAsync(_account, TestEnd)).Single().DeviceName);
    }

    [Fact]
    public async Task Start_ShortensALongNameOfADevice()
    {
        await StartAsync(new string('a', 1_000));

        Assert.Equal(64, (await _test.Sessions.ListAsync(_account, TestEnd)).Single().DeviceName.Length);
    }

    private async Task<SessionKey> StartAsync(string deviceName)
    {
        return await _test.Database.WriteAsync(
            connection => _test.Sessions.Start(connection, _account, deviceName),
            TestEnd);
    }
}
