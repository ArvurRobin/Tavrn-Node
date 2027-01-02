using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Node.Backups;
using Tavrn.Node.Files;

namespace Tavrn.Node.Restore;

/// <summary>
/// Brings the uploaded files back that a restored database knows. They go straight into the data folder, because their
/// names come from their content: they can never replace something else.
/// </summary>
internal sealed class RestoredContents
{
    // How the file of a move names them.
    private const string PartPrefix = ContentFolder.Name + "/";

    private readonly ContentFolder _folder;
    private readonly string _path;

    public RestoredContents(string dataFolder)
    {
        _folder = new ContentFolder(dataFolder);
        _path = Path.Combine(dataFolder, ContentFolder.Name);
    }

    /// <summary>Names a file within the file of a move.</summary>
    public static string PartName(byte[] hash)
    {
        return PartPrefix + Convert.ToHexStringLower(hash);
    }

    /// <summary>Returns where a part of the file of a move belongs, or nothing if it is no uploaded file.</summary>
    public string? FindPath(string partName)
    {
        return partName.StartsWith(PartPrefix, StringComparison.Ordinal)
            && ContentFolder.TryReadHash(partName[PartPrefix.Length..], out byte[] hash)
                ? PrepareFolder(hash)
                : null;
    }

    /// <summary>Makes sure that every file is there and undamaged.</summary>
    /// <param name="databaseFile">The restored database.</param>
    /// <param name="copies">The copies beside the backup.</param>
    /// <param name="pace">How fast to work.</param>
    /// <returns>How many files are lost.</returns>
    /// <exception cref="IOException">A file cannot be written.</exception>
    public int Restore(string databaseFile, BackupFileStore copies, Pace pace)
    {
        using SqliteConnection connection = Open(databaseFile);
        int lost = 0;
        foreach (StoredFile file in FileBackup.ListAll(connection))
        {
            pace.Continue();
            string path = PrepareFolder(file.Hash);
            if (!HasContent(path, file.Hash) && !copies.TryRestore(file.Hash, path, pace))
            {
                lost++;
            }
        }

        return lost;
    }

    /// <summary>
    /// Lists the files that the restored database does not know. They belong to the data from before.
    /// </summary>
    public List<string> ListOthers(string databaseFile)
    {
        using SqliteConnection connection = Open(databaseFile);
        return [.. _folder.ListContents()
            .Where(content => !FileStore.IsKnown(connection, content.Hash))
            .Select(content => content.Path)];
    }

    /// <summary>Moves files into the folder with the data from before.</summary>
    public void MoveTo(string replaced, IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            string target = Path.Combine(replaced, ContentFolder.Name, Path.GetRelativePath(_path, path));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(path, target);
        }
    }

    private static SqliteConnection Open(string databaseFile)
    {
        var connection = new SqliteConnection($"Data Source={databaseFile};Mode=ReadOnly;Pooling=False");
        connection.Open();
        return connection;
    }

    private static bool HasContent(string path, byte[] hash)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        using FileStream file = File.OpenRead(path);
        return SHA256.HashData(file).AsSpan().SequenceEqual(hash);
    }

    private string PrepareFolder(byte[] hash)
    {
        string path = _folder.PathOf(hash);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
}
