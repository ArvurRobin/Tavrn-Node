namespace Tavrn.Node.Backups;

/// <summary>How much of one processor core a backup may take.</summary>
internal static class BackupSpeed
{
    /// <summary>At night nobody waits for it, but people may chat.</summary>
    public const double Nightly = 0.05;

    /// <summary>A Node Admin has asked for it, or an update waits for it.</summary>
    public const double Asked = 0.25;
}
