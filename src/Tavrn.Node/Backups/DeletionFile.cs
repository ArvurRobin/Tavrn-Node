using System.Text.Json;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Security;

namespace Tavrn.Node.Backups;

/// <summary>The copy of the list of deletions that lies next to the backups, encrypted like them.</summary>
internal static class DeletionFile
{
    public const string Name = "tavrn-node.tavrn-deletions";

    private const string PartName = "deletions.json";

    /// <exception cref="IOException">The file cannot be written.</exception>
    public static void Write(string folder, BackupManifest manifest, List<Deletion> deletions, Secret key, Pace pace)
    {
        byte[] content = JsonSerializer.SerializeToUtf8Bytes(deletions, BackupJson.Default.ListDeletion);
        BackupPart[] parts = [BackupPart.FromBytes(PartName, content)];
        BackupFile.Write(Path.Combine(folder, Name), manifest, parts, key, pace);
    }

    /// <summary>Returns the list, or nothing if there is none that these keys open.</summary>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    public static List<Deletion>? Read(string folder, string nodeId, IReadOnlyList<Secret> keys)
    {
        string path = Path.Combine(folder, Name);
        if (!File.Exists(path))
        {
            return null;
        }

        using FileStream file = File.OpenRead(path);
        using BackupReader? reader = BackupReader.TryOpen(file, keys);
        if (reader is null || reader.Manifest.ProgramId != nodeId)
        {
            return null;
        }

        if (reader.ReadNext() is not (PartName, Stream content))
        {
            throw new InvalidDataException("The list of deletions is damaged.");
        }

        return JsonSerializer.Deserialize(content, BackupJson.Default.ListDeletion);
    }
}
