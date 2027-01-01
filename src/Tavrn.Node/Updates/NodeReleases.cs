using System.Reflection;
using Tavrn.Hosting.Updates;
using Tavrn.Node.Backups;

namespace Tavrn.Node.Updates;

/// <summary>Whose versions this Node accepts, and which one it is itself.</summary>
internal static class NodeReleases
{
    // Written into the program while building, see the project file.
    private const string KeyName = "ReleasePublicKeys";

    /// <summary>The version of the running program.</summary>
    public static readonly Version OwnVersion = ReleaseVersion.Of(typeof(NodeReleases).Assembly);

    /// <summary>The keys of Tavrn.</summary>
    public static readonly ReleaseTrust Trust = new(BackupMaker.Program, ReadKeys());

    private static byte[][] ReadKeys()
    {
        return
        [
            .. typeof(NodeReleases).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .Where(one => one.Key == KeyName)
                .SelectMany(one => one.Value!.Split(';', StringSplitOptions.RemoveEmptyEntries))
                .Select(Convert.FromBase64String),
        ];
    }
}
