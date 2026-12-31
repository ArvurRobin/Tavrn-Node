namespace Tavrn.Node.Administration;

/// <summary>Names the account that a Node Admin wants to change.</summary>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
internal sealed record AccountRequest(long AccountId);
