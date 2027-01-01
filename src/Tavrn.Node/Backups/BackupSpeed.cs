namespace Tavrn.Node.Backups;

/// <summary>How much of one processor core a backup may take.</summary>
internal static class BackupSpeed
{
    /// <summary>
    /// At night nobody waits for it, but people may chat. Measured with 200 people and 10 messages per second: 0.05
    /// took the Node from 8 to 12 % of a core, above its target of 10 %.
    /// </summary>
    public const double Nightly = 0.02;

    /// <summary>A Node Admin has asked for it, or an update waits for it.</summary>
    public const double Asked = 0.25;
}
