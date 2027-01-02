using System.Globalization;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Files;

/// <summary>
/// The folder "files" in the data folder. Finished files are named by the hash of their content, and lie in 256 folders,
/// because many thousands in one are slow on some systems. Unfinished uploads lie in a folder of their own.
/// </summary>
internal sealed class ContentFolder
{
    public const string Name = "files";

    /// <summary>
    /// What always stays free. Without it, the database could not save messages any more, and updates and backups would
    /// fail.
    /// </summary>
    public const long ReservedBytes = 1024L * 1024 * 1024;

    private const string UploadsName = "uploads";

    private readonly string _path;
    private readonly string _uploadsPath;
    private readonly Func<long> _readFreeBytes;

    public ContentFolder(DataFolder dataFolder)
        : this(dataFolder.Path)
    {
    }

    /// <param name="dataFolder">The full path of the data folder.</param>
    /// <param name="readFreeBytes">Replaces the free space of the disk in tests.</param>
    public ContentFolder(string dataFolder, Func<long>? readFreeBytes = null)
    {
        _path = Path.Combine(dataFolder, Name);
        _uploadsPath = Path.Combine(_path, UploadsName);
        _readFreeBytes = readFreeBytes ?? (() => new DriveInfo(dataFolder).AvailableFreeSpace);
    }

    /// <summary>True if the disk has so little space left that no uploads are accepted.</summary>
    public bool IsDiskNearlyFull => !HasRoomFor(0);

    public bool HasRoomFor(long bytes)
    {
        return _readFreeBytes() - ReservedBytes >= bytes;
    }

    /// <summary>Returns where the content with this hash belongs, whether or not it is there.</summary>
    public string PathOf(ReadOnlySpan<byte> hash)
    {
        string name = Convert.ToHexStringLower(hash);
        return Path.Combine(_path, name[..2], name);
    }

    /// <summary>Opens the content with this hash for reading from its beginning to its end.</summary>
    /// <returns>Nothing if the file was deleted in this moment, or if the disk has lost it.</returns>
    public FileStream? TryOpen(ReadOnlySpan<byte> hash)
    {
        try
        {
            // Without a buffer of its own, because the content is copied in large pieces anyway.
            return new FileStream(
                PathOf(hash),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete,
                bufferSize: 0,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Returns where an unfinished upload lies, and makes sure that its folder is there.</summary>
    public string PathOfUpload(long upload)
    {
        Directory.CreateDirectory(_uploadsPath);
        return Path.Combine(_uploadsPath, upload.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Moves a file to where its hash says. If the same content is already there, that one stays.</summary>
    public void Keep(string path, ReadOnlySpan<byte> hash)
    {
        string target = PathOf(hash);
        if (File.Exists(target))
        {
            File.Delete(path);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(path, target);
    }

    /// <summary>Lists the unfinished uploads on the disk.</summary>
    public IEnumerable<(long Upload, string Path)> ListUploads()
    {
        if (!Directory.Exists(_uploadsPath))
        {
            yield break;
        }

        foreach (string path in Directory.EnumerateFiles(_uploadsPath))
        {
            if (long.TryParse(Path.GetFileName(path), CultureInfo.InvariantCulture, out long upload))
            {
                yield return (upload, path);
            }
        }
    }

    /// <summary>Lists the finished files on the disk.</summary>
    public IEnumerable<(byte[] Hash, string Path)> ListContents()
    {
        if (!Directory.Exists(_path))
        {
            yield break;
        }

        foreach (string folder in Directory.EnumerateDirectories(_path, "??"))
        {
            foreach (string path in Directory.EnumerateFiles(folder))
            {
                if (TryReadHash(Path.GetFileName(path), out byte[] hash))
                {
                    yield return (hash, path);
                }
            }
        }
    }

    /// <summary>Reads the name of a finished file.</summary>
    public static bool TryReadHash(string name, out byte[] hash)
    {
        hash = new byte[32];
        return name.Length == 2 * hash.Length
            && Convert.FromHexString(name, hash, out _, out _) == System.Buffers.OperationStatus.Done;
    }
}
