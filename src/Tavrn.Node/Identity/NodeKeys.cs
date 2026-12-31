using Tavrn.Hosting.Security;

namespace Tavrn.Node.Identity;

/// <summary>The keys that make this Node the one it is.</summary>
/// <param name="NodeId">The name that follows from the Node's first key.</param>
/// <param name="SigningKey">Proves to apps and other Nodes that they talk to this Node.</param>
/// <param name="BackupKey">Encrypts the backups. Without a recovery file, nobody can open them elsewhere.</param>
internal sealed record NodeKeys(NodeId NodeId, SigningKey SigningKey, Secret BackupKey) : IDisposable
{
    /// <summary>Creates the content of the recovery file that the Node Admin keeps in a safe place.</summary>
    public byte[] CreateRecoveryFile(string password, TimeProvider time)
    {
        // Not disposed, because the keys stay in use.
        var keys = new RecoveryKeys(SigningKey, [BackupKey]);
        return RecoveryFile.Create(keys, password, time);
    }

    public void Dispose()
    {
        SigningKey.Dispose();
        BackupKey.Dispose();
    }
}
