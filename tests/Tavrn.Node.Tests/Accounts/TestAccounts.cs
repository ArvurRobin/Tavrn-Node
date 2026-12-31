using Microsoft.Data.Sqlite;
using OtpNet;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Identity;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

/// <summary>The accounts of a Node in a temporary folder, without the rest of the program.</summary>
internal sealed class TestAccounts : IAsyncDisposable
{
    public const string Password = "correct horse battery";

    private readonly TemporaryFolder _temporary = new();
    private readonly OneTimeCode[] _backupCodes = [OneTimeCode.Create(), OneTimeCode.Create()];
    private Database? _database;
    private NodeKeys? _keys;

    public TestClock Clock { get; } = new();

    public PasswordHasher Passwords { get; } = new();

    public AuthenticatorSecret Authenticator { get; } = AuthenticatorSecret.Create();

    public Database Database => _database!;

    public NodeKeys Keys => _keys!;

    public AccountService Accounts { get; private set; } = null!;

    public AccountAdministration Administration { get; private set; } = null!;

    public SecondFactor SecondFactor { get; private set; } = null!;

    public Sessions Sessions { get; private set; } = null!;

    /// <summary>The backup codes of every account that a test creates.</summary>
    public IReadOnlyList<OneTimeCode> BackupCodes => _backupCodes;

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(NodeHost).Assembly);
        Assert.True(Database.TryOpen(_temporary.File("tavrn.db"), changes, TimeProvider.System, out _database));
        var store = new NodeKeyStore(DataFolder.Open(_temporary.Path), _database);
        _keys = (await store.OpenAsync(cancellationToken)).Keys!;
        Accounts = new AccountService(_database, Passwords, _keys, Clock);
        Administration = new AccountAdministration(_database, Clock);
        SecondFactor = new SecondFactor(_database, _keys, Clock);
        Sessions = new Sessions(_database, Clock);
    }

    public NewAccount NewAccount(string username)
    {
        return new NewAccount(username, Password, Authenticator, UsedStep: 123, _backupCodes);
    }

    /// <summary>Returns what the authenticator app shows now. Each code works only once.</summary>
    public string ShowCode()
    {
        return new Totp(Authenticator.Bytes.ToArray()).ComputeTotp(Clock.Now.UtcDateTime);
    }

    /// <summary>Waits until the authenticator app shows a new code, and returns it.</summary>
    public string ShowNextCode()
    {
        Clock.Now += TimeSpan.FromSeconds(30);
        return ShowCode();
    }

    public async Task<AccountId> FindIdAsync(string username, CancellationToken cancellationToken)
    {
        // Only names from tests, so they can be part of the text.
        string sql = $"SELECT account_id FROM accounts WHERE username = '{username}'";
        return new AccountId((long)await ReadAsync(sql, cancellationToken));
    }

    public async Task<object> ReadAsync(string sql, CancellationToken cancellationToken)
    {
        return await Database.ReadAsync(Read, cancellationToken);

        object Read(SqliteConnection connection)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar()!;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _keys?.Dispose();
        await Database.DisposeAsync();
        Authenticator.Dispose();
        Passwords.Dispose();
        _temporary.Dispose();
    }
}
