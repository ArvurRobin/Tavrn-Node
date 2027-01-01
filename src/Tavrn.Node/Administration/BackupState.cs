using Tavrn.Node.Backups;

namespace Tavrn.Node.Administration;

/// <summary>What the page for Node Admins shows about backups.</summary>
/// <param name="Settings">What the Node Admins have chosen.</param>
/// <param name="Folder">The full path of the folder in use.</param>
/// <param name="Backups">The newest first.</param>
/// <param name="IsRunning">True while one is being made.</param>
/// <param name="IsOverdue">True if the nightly backup has not worked for two days.</param>
/// <param name="Failure">The last try, if it has failed.</param>
internal sealed record BackupState(
    BackupSettings Settings,
    string Folder,
    IReadOnlyList<ListedBackup> Backups,
    bool IsRunning,
    bool IsOverdue,
    BackupFailure? Failure);
