namespace Tavrn.Node.Reset;

/// <summary>The account has a new login.</summary>
/// <param name="BackupCodes">Each replaces the authenticator once. The Node does not show them again.</param>
internal sealed record CompletedReset(IReadOnlyList<string> BackupCodes);
