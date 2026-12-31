namespace Tavrn.Node.Accounts;

/// <summary>A new row in the table of the accounts.</summary>
/// <param name="Id">Chosen within the same change.</param>
/// <param name="Username">Must be free.</param>
/// <param name="PasswordHash">Never the password itself.</param>
/// <param name="IsNodeAdmin">Whether the account may run the Node.</param>
/// <param name="IsWaiting">Whether a Node Admin still has to approve the account.</param>
/// <param name="CreatedAt">Milliseconds since 1970, UTC.</param>
internal sealed record AccountRow(
    AccountId Id,
    string Username,
    byte[] PasswordHash,
    bool IsNodeAdmin,
    bool IsWaiting,
    long CreatedAt);
