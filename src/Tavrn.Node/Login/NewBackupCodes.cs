namespace Tavrn.Node.Login;

/// <summary>The new backup codes. The Node does not show them again.</summary>
internal sealed record NewBackupCodes(IReadOnlyList<string> BackupCodes);
