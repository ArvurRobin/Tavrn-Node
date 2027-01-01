namespace Tavrn.Node.Administration;

/// <summary>Names the account for an action that a device left unlocked must not be enough for.</summary>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
/// <param name="Code">Confirms the action with the second factor of the Node Admin.</param>
internal sealed record ConfirmedAccountRequest(long AccountId, string Code);
