namespace Tavrn.Node.Administration;

/// <summary>Approves or refuses an account.</summary>
/// <param name="AccountId">From <see cref="Accounts.WaitingAccount"/>.</param>
internal sealed record WaitingAccountRequest(long AccountId);
