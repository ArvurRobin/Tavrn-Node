using System.Security.Cryptography;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Identity;

public sealed class NodeKeyStoreTests : IAsyncLifetime
{
    private readonly TemporaryFolder _temporary = new();
    private Database? _database;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private string SigningKeyFile => _temporary.File("node.key");

    private string BackupKeyFile => _temporary.File("backup.key");

    public ValueTask InitializeAsync()
    {
        OpenDatabase("tavrn.db");
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _database!.DisposeAsync();
        _temporary.Dispose();
    }

    [Fact]
    public async Task Open_OnTheFirstStart_CreatesKeysAndTheNodeId()
    {
        using NodeKeys keys = await OpenSuccessfullyAsync();

        string expectedId = Convert.ToHexStringLower(SHA256.HashData(keys.SigningKey.PublicKey.Span));
        Assert.Equal(expectedId, keys.NodeId.Text);
        Assert.True(File.Exists(SigningKeyFile));
        Assert.Equal(keys.BackupKey.Bytes.ToArray(), await File.ReadAllBytesAsync(BackupKeyFile, TestEnd));
    }

    [Fact]
    public async Task Open_OnALaterStart_ReturnsTheSameKeys()
    {
        using NodeKeys first = await OpenSuccessfullyAsync();

        using NodeKeys second = await OpenSuccessfullyAsync();

        Assert.Equal(first.NodeId, second.NodeId);
        Assert.Equal(first.SigningKey.PublicKey.ToArray(), second.SigningKey.PublicKey.ToArray());
        Assert.Equal(first.BackupKey.Bytes.ToArray(), second.BackupKey.Bytes.ToArray());
        Assert.Equal(first.SecretsKey.Bytes.ToArray(), second.SecretsKey.Bytes.ToArray());
    }

    [Theory]
    [InlineData("node.key")]
    [InlineData("backup.key")]
    [InlineData("secrets.key")]
    public async Task Open_WhenAKeyIsMissing_IsRefusedAndCreatesNoNewOne(string fileName)
    {
        (await OpenSuccessfullyAsync()).Dispose();
        File.Delete(_temporary.File(fileName));

        string problem = await OpenAndFailAsync();

        Assert.Contains("missing", problem, StringComparison.Ordinal);
        Assert.False(File.Exists(_temporary.File(fileName)));
    }

    [Theory]
    [InlineData("node.key")]
    [InlineData("backup.key")]
    [InlineData("secrets.key")]
    public async Task Open_WhenAKeyIsDamaged_IsRefused(string fileName)
    {
        (await OpenSuccessfullyAsync()).Dispose();
        await File.WriteAllTextAsync(_temporary.File(fileName), "damaged", TestEnd);

        string problem = await OpenAndFailAsync();

        Assert.Contains($"{fileName} is damaged", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_WithTheKeyOfAnotherNode_IsRefused()
    {
        (await OpenSuccessfullyAsync()).Dispose();
        using SigningKey other = SigningKey.Create();
        using Secret exported = other.Export();
        await File.WriteAllBytesAsync(SigningKeyFile, exported.Bytes.ToArray(), TestEnd);

        string problem = await OpenAndFailAsync();

        Assert.Contains("another Node", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_WhenTheDatabaseWasLost_IsRefusedAndKeepsTheKeys()
    {
        (await OpenSuccessfullyAsync()).Dispose();
        byte[] before = await File.ReadAllBytesAsync(SigningKeyFile, TestEnd);
        await _database!.DisposeAsync();
        OpenDatabase("empty.db");

        string problem = await OpenAndFailAsync();

        Assert.Contains("the database does not know them", problem, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(SigningKeyFile, TestEnd));
    }

    [Fact]
    public async Task Open_WhenSavingFails_LeavesNothingBehindAndWorksLater()
    {
        // A folder in the way makes writing the second key fail.
        string inTheWay = BackupKeyFile + ".new";
        Directory.CreateDirectory(inTheWay);
        await Assert.ThrowsAnyAsync<Exception>(OpenAsync);
        Assert.False(File.Exists(SigningKeyFile));
        Directory.Delete(inTheWay);

        using NodeKeys keys = await OpenSuccessfullyAsync();

        Assert.True(File.Exists(SigningKeyFile));
    }

    [Fact]
    public async Task CreateRecoveryFile_HoldsTheKeysOfThisNode()
    {
        const string Password = "a long enough password";
        using NodeKeys keys = await OpenSuccessfullyAsync();

        byte[] file = keys.CreateRecoveryFile(Password, new TestClock());

        Assert.Equal(RecoveryFileProblem.None, RecoveryFile.TryOpen(file, Password, out RecoveryKeys? opened));
        Assert.Equal(keys.NodeId, NodeId.From(opened!.ProgramKey.PublicKey));
        Assert.Equal(keys.BackupKey.Bytes.ToArray(), Assert.Single(opened.BackupKeys).Bytes.ToArray());
        opened.Dispose();
    }

    private void OpenDatabase(string fileName)
    {
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(NodeHost).Assembly);
        Assert.True(Database.TryOpen(_temporary.File(fileName), changes, TimeProvider.System, out _database));
    }

    private Task<NodeKeysResult> OpenAsync()
    {
        return new NodeKeyStore(DataFolder.Open(_temporary.Path), _database!).OpenAsync(TestEnd);
    }

    private async Task<NodeKeys> OpenSuccessfullyAsync()
    {
        NodeKeysResult result = await OpenAsync();
        Assert.Null(result.Problem);
        return result.Keys!;
    }

    private async Task<string> OpenAndFailAsync()
    {
        NodeKeysResult result = await OpenAsync();
        Assert.Null(result.Keys);
        return result.Problem!;
    }
}
