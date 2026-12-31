namespace Tavrn.Node.Accounts;

/// <summary>What is stored to check the password of an account.</summary>
/// <param name="Id">The account.</param>
/// <param name="PasswordHash">Never the password itself.</param>
/// <param name="IsWaiting">Whether a Node Admin still has to approve the account.</param>
/// <param name="SuspensionReason">Nothing unless a Node Admin has suspended the account.</param>
/// <param name="DeletedAt">Nothing unless the account is in the archive. Milliseconds since 1970, UTC.</param>
internal sealed record LoginRow(
    AccountId Id,
    byte[] PasswordHash,
    bool IsWaiting,
    string? SuspensionReason,
    long? DeletedAt);
