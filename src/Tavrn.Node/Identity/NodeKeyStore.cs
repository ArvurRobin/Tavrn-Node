using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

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
    private const int BackupKeyBytes = 32;

    private const string ReadNodeIdSql = "SELECT value FROM node_settings WHERE key = 'node_id'";
    private const string AddNodeIdSql = "INSERT INTO node_settings (key, value) VALUES ('node_id', $nodeId)";

    private readonly string _signingKeyFile;
    private readonly string _backupKeyFile;
    private readonly Database _database;

    public NodeKeyStore(DataFolder dataFolder, Database database)
    {
        _signingKeyFile = Path.Combine(dataFolder.Path, "node.key");
        _backupKeyFile = Path.Combine(dataFolder.Path, "backup.key");
        _database = database;
    }

    /// <summary>Loads the keys, or creates them if this Node has never run before.</summary>
    /// <exception cref="IOException">A key file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The Node has no right to use a key file.</exception>
    public async Task<NodeKeysResult> OpenAsync(CancellationToken cancellationToken)
    {
        string? knownNodeId = await _database.ReadAsync(ReadNodeId, cancellationToken);
        if (knownNodeId is not null)
        {
            return Load(new NodeId(knownNodeId));
        }

        if (File.Exists(_signingKeyFile) || File.Exists(_backupKeyFile))
        {
            return NodeKeysResult.Failed(
                "It contains the keys of a Node, but the database does not know them. If the database was lost, "
                + "restore a backup. To start as a new Node instead, first move node.key and backup.key away.");
        }

        return await CreateAsync(cancellationToken);
    }

    private NodeKeysResult Load(NodeId knownNodeId)
    {
        if (!File.Exists(_signingKeyFile) || !File.Exists(_backupKeyFile))
        {
            return NodeKeysResult.Failed("node.key or backup.key is missing. Put the file back from a copy.");
        }

        byte[] exported = File.ReadAllBytes(_signingKeyFile);
        bool isUsable = SigningKey.TryImport(exported, out SigningKey? signingKey);
        CryptographicOperations.ZeroMemory(exported);
        if (!isUsable || signingKey is null)
        {
            return NodeKeysResult.Failed("node.key is damaged. Put the file back from a copy.");
        }

        var keys = new NodeKeys(
            NodeId.From(signingKey.PublicKey),
            signingKey,
            new Secret(File.ReadAllBytes(_backupKeyFile)));

        string? problem = FindProblem(keys, knownNodeId);
        if (problem is null)
        {
            return new NodeKeysResult(keys, null);
        }

        keys.Dispose();
        return NodeKeysResult.Failed(problem);
    }

    private static string? FindProblem(NodeKeys keys, NodeId knownNodeId)
    {
        if (keys.NodeId != knownNodeId)
        {
            return "node.key belongs to another Node than the database. Put the right file back from a copy.";
        }

        return keys.BackupKey.Bytes.Length == BackupKeyBytes
            ? null
            : "backup.key is damaged. Put the file back from a copy.";
    }

    private async Task<NodeKeysResult> CreateAsync(CancellationToken cancellationToken)
    {
        var signingKey = SigningKey.Create();
        var keys = new NodeKeys(
            NodeId.From(signingKey.PublicKey),
            signingKey,
            Secret.CreateRandom(BackupKeyBytes));

        try
        {
            SaveFiles(keys);

            // Last, so that the database never knows keys that were not saved.
            await _database.WriteAsync(connection => AddNodeId(connection, keys.NodeId), cancellationToken);
            return new NodeKeysResult(keys, null);
        }
        catch
        {
            // For example a full disk. Without this, the next start would find keys that the database does not know.
            File.Delete(_signingKeyFile);
            File.Delete(_backupKeyFile);
            keys.Dispose();
            throw;
        }
    }

    private void SaveFiles(NodeKeys keys)
    {
        using Secret exported = keys.SigningKey.Export();
        DurableFile.Create(_signingKeyFile, exported.Bytes);
        DurableFile.Create(_backupKeyFile, keys.BackupKey.Bytes);
    }

    private static string? ReadNodeId(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ReadNodeIdSql;
        return (string?)command.ExecuteScalar();
    }

    private static int AddNodeId(SqliteConnection connection, NodeId nodeId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddNodeIdSql;
        command.Parameters.AddWithValue("$nodeId", nodeId.Text);
        return command.ExecuteNonQuery();
    }
}
