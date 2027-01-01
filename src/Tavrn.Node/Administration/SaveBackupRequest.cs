using Tavrn.Node.Backups;

namespace Tavrn.Node.Administration;

/// <summary>Changes when and where backups are made.</summary>
/// <param name="Settings">The new settings.</param>
/// <param name="Code">The second factor, because the folder is a place on the machine.</param>
internal sealed record SaveBackupRequest(BackupSettings Settings, string Code);
