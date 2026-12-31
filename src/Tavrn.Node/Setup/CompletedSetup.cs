namespace Tavrn.Node.Setup;

/// <summary>What the Node Admin must save now, because the Node does not show it again.</summary>
/// <param name="BackupCodes">Each replaces the authenticator once.</param>
/// <param name="RecoveryFile">The content of the file, which is text.</param>
internal sealed record CompletedSetup(IReadOnlyList<string> BackupCodes, string RecoveryFile);
