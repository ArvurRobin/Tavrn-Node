using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Identity;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class AccountServiceTests : IAsyncLifetime
{
    private const string Password = "correct horse battery";

    private readonly TemporaryFolder _temporary = new();
    private readonly PasswordHasher _passwords = new();
    private readonly AuthenticatorSecret _authenticator = AuthenticatorSecret.Create();
    private readonly OneTimeCode[] _backupCodes = [OneTimeCode.Create(), OneTimeCode.Create()];
    private Database? _database;
    private NodeKeys? _keys;
    private AccountService? _accounts;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(NodeHost).Assembly);
        Assert.True(Database.TryOpen(_temporary.File("tavrn.db"), changes, TimeProvider.System, out _database));
        _keys = (await new NodeKeyStore(DataFolder.Open(_temporary.Path), _database).OpenAsync(TestEnd)).Keys!;
        _accounts = new AccountService(_database, _passwords, _keys, new TestClock());
    }

    public async ValueTask DisposeAsync()
    {
        _keys!.Dispose();
        await _database!.DisposeAsync();
        _authenticator.Dispose();
        _passwords.Dispose();
        _temporary.Dispose();
    }

    [Fact]
    public async Task CreateFirstNodeAdmin_StoresOnlyProtectedSecrets()
    {
        Assert.False(await _accounts!.HasNodeAdminAsync(TestEnd));

        Assert.True(await _accounts.TryCreateFirstNodeAdminAsync(NewAccount("Robin"), TestEnd));

        Assert.True(await _accounts.HasNodeAdminAsync(TestEnd));
        long id = (long)await ReadAsync("SELECT account_id FROM accounts WHERE username = 'ROBIN'");
        Assert.InRange(id, 1_000_000, 9_999_999);

        byte[] passwordHash = (byte[])await ReadAsync("SELECT password_hash FROM accounts");
        Assert.True(await _passwords.MatchesAsync(Password, passwordHash, TestEnd));

        byte[] sealedSecret = (byte[])await ReadAsync("SELECT sealed_secret FROM authenticators");
        var box = new SecretBox(_keys!.SecretsKey);
        Assert.True(box.TryOpen(sealedSecret, $"authenticator of account {id}", out Secret? opened));
        Assert.Equal(_authenticator.Bytes, opened.Bytes);

        Assert.Equal(123L, await ReadAsync("SELECT last_used_step FROM authenticators"));
        Assert.Equal(2L, await ReadAsync("SELECT COUNT(*) FROM backup_codes"));
    }

    [Fact]
    public async Task CreateFirstNodeAdmin_WhenSeveralTryAtOnce_CreatesOnlyOne()
    {
        Task<bool>[] tries =
        [
            .. Enumerable.Range(1, 4).Select(
                number => _accounts!.TryCreateFirstNodeAdminAsync(NewAccount($"admin{number}"), TestEnd)),
        ];

        bool[] results = await Task.WhenAll(tries);

        Assert.Single(results, wasCreated => wasCreated);
        Assert.Equal(1L, await ReadAsync("SELECT COUNT(*) FROM accounts"));
    }

    private NewAccount NewAccount(string username)
    {
        return new NewAccount(username, Password, _authenticator, UsedStep: 123, _backupCodes);
    }

    private async Task<object> ReadAsync(string sql)
    {
        return await _database!.ReadAsync(Read, TestEnd);

        object Read(SqliteConnection connection)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar()!;
        }
    }
}
