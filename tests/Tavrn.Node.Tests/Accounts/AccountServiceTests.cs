using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class AccountServiceTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task CreateFirstNodeAdmin_StoresOnlyProtectedSecrets()
    {
        Assert.False(await _test.Accounts.HasNodeAdminAsync(TestEnd));

        Assert.True(await _test.Accounts.TryCreateFirstNodeAdminAsync(
            _test.NewAccount("Robin"),
            serverName: null,
            TestEnd));

        Assert.True(await _test.Accounts.HasNodeAdminAsync(TestEnd));
        long id = (long)await ReadAsync("SELECT account_id FROM accounts WHERE username = 'ROBIN'");
        Assert.InRange(id, 1_000_000, 9_999_999);

        byte[] passwordHash = (byte[])await ReadAsync("SELECT password_hash FROM accounts");
        Assert.True(await _test.Passwords.MatchesAsync(TestAccounts.Password, passwordHash, TestEnd));

        byte[] sealedSecret = (byte[])await ReadAsync("SELECT sealed_secret FROM authenticators");
        var box = new SecretBox(_test.Keys.SecretsKey);
        Assert.True(box.TryOpen(sealedSecret, $"authenticator of account {id}", out Secret? opened));
        Assert.Equal(_test.Authenticator.Bytes, opened.Bytes);

        Assert.Equal(123L, await ReadAsync("SELECT last_used_step FROM authenticators"));
        Assert.Equal(2L, await ReadAsync("SELECT COUNT(*) FROM backup_codes"));
    }

    [Fact]
    public async Task CreateFirstNodeAdmin_WhenSeveralTryAtOnce_CreatesOnlyOne()
    {
        Task<bool>[] tries =
        [
            .. Enumerable.Range(1, 4).Select(
                number => _test.Accounts.TryCreateFirstNodeAdminAsync(
                    _test.NewAccount($"admin{number}"),
                    serverName: null,
                    TestEnd)),
        ];

        bool[] results = await Task.WhenAll(tries);

        Assert.Single(results, wasCreated => wasCreated);
        Assert.Equal(1L, await ReadAsync("SELECT COUNT(*) FROM accounts"));
    }

    [Theory]
    [InlineData(true, 1L)]
    [InlineData(false, 0L)]
    public async Task SignUp_CreatesANormalAccount(bool isWaiting, long storedAsWaiting)
    {
        SignUpResult result = await _test.Accounts.SignUpAsync(_test.NewAccount("anna"), isWaiting, TestEnd);

        Assert.Equal(SignUpResult.Created, result);
        Assert.Equal(0L, await ReadAsync("SELECT is_node_admin FROM accounts"));
        Assert.Equal(storedAsWaiting, await ReadAsync("SELECT is_waiting FROM accounts"));
    }

    [Fact]
    public async Task SignUp_WhenSeveralWantTheSameNameAtOnce_CreatesOnlyOne()
    {
        string[] names = ["anna", "Anna", "ANNA"];

        SignUpResult[] results = await Task.WhenAll(
            names.Select(name => _test.Accounts.SignUpAsync(_test.NewAccount(name), isWaiting: false, TestEnd)));

        Assert.Single(results, SignUpResult.Created);
        Assert.Equal(2, results.Count(result => result == SignUpResult.UsernameTaken));
    }

    private Task<object> ReadAsync(string sql)
    {
        return _test.ReadAsync(sql, TestEnd);
    }
}
