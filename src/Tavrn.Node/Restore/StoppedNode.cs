using System.Diagnostics.CodeAnalysis;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Restore;

/// <summary>The data folder of a Node that does not run, and cannot be started until this is disposed.</summary>
internal sealed class StoppedNode : IDisposable
{
    private readonly DataFolderLock _lock;

    private StoppedNode(DataFolder dataFolder, DataFolderLock folderLock)
    {
        DataFolder = dataFolder;
        _lock = folderLock;
    }

    public DataFolder DataFolder { get; }

    /// <summary>Opens the folder, or tells the person at the console why that is not possible.</summary>
    /// <param name="path">The data folder.</param>
    /// <param name="node">Dispose it before the Node starts.</param>
    /// <param name="mayBeEmpty">True if the folder needs no Node in it.</param>
    public static bool TryOpen(string path, [NotNullWhen(true)] out StoppedNode? node, bool mayBeEmpty = false)
    {
        node = null;
        if (!mayBeEmpty && !File.Exists(Path.Combine(path, "tavrn.db")))
        {
            Console.Error.WriteLine($"The folder '{path}' holds no data of a Node.");
            return false;
        }

        if (!DataFolderOpener.TryOpenDataFolder(path, out DataFolder? dataFolder))
        {
            return false;
        }

        if (!DataFolderOpener.TryLock(dataFolder, out DataFolderLock? folderLock))
        {
            return false;
        }

        node = new StoppedNode(dataFolder, folderLock);
        return true;
    }

    public void Dispose()
    {
        _lock.Dispose();
    }
}
