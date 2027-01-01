using System.Security.Cryptography;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Restore;

/// <summary>Finds the keys that open a backup: on the same machine in the data folder, elsewhere in the recovery
/// file.</summary>
internal static class RestoreKeys
{
    /// <summary>Opens the backup, and writes the keys that are not in it into the folder with its files.</summary>
    /// <param name="options">What the person has asked for.</param>
    /// <param name="dataFolder">May hold the keys.</param>
    /// <param name="file">The backup.</param>
    /// <param name="target">The folder for the restored files.</param>
    /// <returns>The backup, and the keys that open the list of deletions. None for the file of a move.</returns>
    /// <exception cref="RestoreException">It cannot be opened.</exception>
    public static (BackupReader Backup, IReadOnlyList<Secret> Keys) Open(
        StartOptions options,
        DataFolder dataFolder,
        Stream file,
        string target)
    {
        if (BackupReader.NeedsPassword(file))
        {
            string password = ConsolePassword.Ask("Password of the file");
            BackupReader? moved = BackupReader.TryOpen(file, password);
            return (moved ?? throw new RestoreException("The file cannot be opened. Is the password right?"), []);
        }

        using RecoveryKeys keys = options.RecoveryFile is string path ? ReadRecoveryFile(path) : ReadFolder(dataFolder);
        BackupReader backup = BackupReader.TryOpen(file, keys.BackupKeys) ?? throw new RestoreException(
            "The backup cannot be opened. It is damaged, or it belongs to another Node than the keys.");
        if (backup.Manifest.ProgramId != NodeId.From(keys.ProgramKey.PublicKey).Text)
        {
            backup.Dispose();
            throw new RestoreException("The backup belongs to another Node than the keys.");
        }

        using Secret programKey = keys.ProgramKey.Export();
        DurableFile.Create(Path.Combine(target, NodeKeyStore.SigningKeyName), programKey.Bytes);
        DurableFile.Create(Path.Combine(target, NodeKeyStore.BackupKeyName), keys.BackupKeys[0].Bytes);
        return (backup, [.. keys.BackupKeys.Select(key => new Secret(key.Bytes.ToArray()))]);
    }

    private static RecoveryKeys ReadRecoveryFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new RestoreException($"The recovery file '{path}' does not exist.");
        }

        byte[] content = File.ReadAllBytes(path);
        string password = ConsolePassword.Ask("Password of the recovery file");
        RecoveryFileProblem problem = RecoveryFile.TryOpen(content, password, out RecoveryKeys? keys);
        return keys ?? throw new RestoreException(problem switch
        {
            RecoveryFileProblem.WrongPasswordOrChanged => "The recovery file cannot be opened. Is the password right?",
            RecoveryFileProblem.MadeByNewerVersion =>
                "The recovery file was made by a newer version of the Tavrn Node.",
            _ => $"'{path}' is not a recovery file.",
        });
    }

    private static RecoveryKeys ReadFolder(DataFolder dataFolder)
    {
        string programKeyPath = Path.Combine(dataFolder.Path, NodeKeyStore.SigningKeyName);
        string backupKeyPath = Path.Combine(dataFolder.Path, NodeKeyStore.BackupKeyName);
        if (!File.Exists(programKeyPath) || !File.Exists(backupKeyPath))
        {
            throw new RestoreException(
                "The keys of the Node are not on this machine. Add --recovery-file and the recovery file.");
        }

        byte[] exported = File.ReadAllBytes(programKeyPath);
        bool isUsable = SigningKey.TryImport(exported, out SigningKey? programKey);
        CryptographicOperations.ZeroMemory(exported);
        return isUsable
            ? new RecoveryKeys(programKey!, [new Secret(File.ReadAllBytes(backupKeyPath))])
            : throw new RestoreException(
                "The key of the Node on this machine is damaged. Add --recovery-file and the recovery file.");
    }
}
