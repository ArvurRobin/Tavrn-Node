namespace Tavrn.Node.Administration;

/// <summary>Resets the login of someone who has lost it.</summary>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
/// <param name="Code">Confirms the reset with the second factor of the Node Admin.</param>
internal sealed record ResetLoginRequest(long AccountId, string Code);
