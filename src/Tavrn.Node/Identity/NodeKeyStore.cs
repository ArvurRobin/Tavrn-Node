using System.Security.Cryptography;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Identity;

/// <summary>
/// Keeps the Node's keys as files in the data folder, and creates them on the first start.
/// </summary>
/// <remarks>
/// The database remembers the NodeId. Keys and database therefore notice when one of them is missing or belongs to
/// another Node. Creating new keys in such a case would silently turn the Node into a stranger, so it asks a person.
/// </remarks>
internal sealed class NodeKeyStore
{
    public const string SigningKeyName = "node.key";
    public const string BackupKeyName = "backup.key";
    public const string SecretsKeyName = "secrets.key";

    /// <summary>The files of all keys.</summary>
    public static readonly IReadOnlyList<string> AllNames = [SigningKeyName, BackupKeyName, SecretsKeyName];

    private const int SymmetricKeyBytes = 32;

    private readonly DataFolder _dataFolder;
    private readonly Database _database;

    public NodeKeyStore(DataFolder dataFolder, Database database)
    {
        _dataFolder = dataFolder;
        _database = database;
    }

    /// <summary>Loads the keys, or creates them if this Node has never run before.</summary>
    /// <exception cref="IOException">A key file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The Node has no right to use a key file.</exception>
    public async Task<NodeKeysResult> OpenAsync(CancellationToken cancellationToken)
    {
        string? knownNodeId = await _database.ReadAsync(
            connection => NodeSettingsTable.Read(connection, NodeSettingsTable.NodeId),
            cancellationToken);

        if (knownNodeId is not null)
        {
            return Load(new NodeId(knownNodeId));
        }

        if (AllNames.Any(name => File.Exists(PathOf(name))))
        {
            return NodeKeysResult.Failed(
                "It contains the keys of a Node, but the database does not know them. If the database was lost, "
                + $"restore a backup. To start as a new Node, first move {string.Join(", ", AllNames)} away.");
        }

        return await CreateAsync(cancellationToken);
    }

    private NodeKeysResult Load(NodeId knownNodeId)
    {
        string? missing = AllNames.FirstOrDefault(name => !File.Exists(PathOf(name)));
        if (missing is not null)
        {
            return NodeKeysResult.Failed($"{missing} is missing. Put the file back from a copy.");
        }

        byte[] exported = File.ReadAllBytes(PathOf(SigningKeyName));
        bool isUsable = SigningKey.TryImport(exported, out SigningKey? signingKey);
        CryptographicOperations.ZeroMemory(exported);
        if (!isUsable || signingKey is null)
        {
            return Damaged(SigningKeyName);
        }

        var keys = new NodeKeys(
            NodeId.From(signingKey.PublicKey),
            signingKey,
            new Secret(File.ReadAllBytes(PathOf(BackupKeyName))),
            new Secret(File.ReadAllBytes(PathOf(SecretsKeyName))));

        NodeKeysResult result = Check(keys, knownNodeId);
        if (result.Keys is null)
        {
            keys.Dispose();
        }

        return result;
    }

    private static NodeKeysResult Check(NodeKeys keys, NodeId knownNodeId)
    {
        if (keys.NodeId != knownNodeId)
        {
            return NodeKeysResult.Failed(
                $"{SigningKeyName} belongs to another Node than the database. Put the right file back from a copy.");
        }

        if (keys.BackupKey.Bytes.Length != SymmetricKeyBytes)
        {
            return Damaged(BackupKeyName);
        }

        return keys.SecretsKey.Bytes.Length == SymmetricKeyBytes
            ? new NodeKeysResult(keys, null)
            : Damaged(SecretsKeyName);
    }

    private static NodeKeysResult Damaged(string name)
    {
        return NodeKeysResult.Failed($"{name} is damaged. Put the file back from a copy.");
    }

    private async Task<NodeKeysResult> CreateAsync(CancellationToken cancellationToken)
    {
        var signingKey = SigningKey.Create();
        var keys = new NodeKeys(
            NodeId.From(signingKey.PublicKey),
            signingKey,
            Secret.CreateRandom(SymmetricKeyBytes),
            Secret.CreateRandom(SymmetricKeyBytes));

        try
        {
            SaveFiles(keys);

            // Last, so that the database never knows keys that were not saved.
            await _database.WriteAsync(
                connection => NodeSettingsTable.Write(connection, NodeSettingsTable.NodeId, keys.NodeId.Text),
                cancellationToken);

            return new NodeKeysResult(keys, null);
        }
        catch
        {
            // For example a full disk. Without this, the next start would find keys that the database does not know.
            foreach (string name in AllNames)
            {
                File.Delete(PathOf(name));
            }

            keys.Dispose();
            throw;
        }
    }

    private void SaveFiles(NodeKeys keys)
    {
        using Secret exported = keys.SigningKey.Export();
        DurableFile.Create(PathOf(SigningKeyName), exported.Bytes);
        DurableFile.Create(PathOf(BackupKeyName), keys.BackupKey.Bytes);
        DurableFile.Create(PathOf(SecretsKeyName), keys.SecretsKey.Bytes);
    }

    private string PathOf(string name)
    {
        return Path.Combine(_dataFolder.Path, name);
    }
}
