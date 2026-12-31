namespace Tavrn.Node.SignUp;

/// <summary>The account exists.</summary>
/// <param name="BackupCodes">Each replaces the authenticator once. The Node does not show them again.</param>
/// <param name="IsWaiting">Whether a Node Admin still has to approve the account.</param>
internal sealed record CompletedSignUp(IReadOnlyList<string> BackupCodes, bool IsWaiting);
