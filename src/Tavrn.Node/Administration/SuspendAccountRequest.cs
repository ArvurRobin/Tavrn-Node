namespace Tavrn.Node.Administration;

/// <summary>Suspends an account.</summary>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
/// <param name="Reason">The owner sees it when trying to log in.</param>
internal sealed record SuspendAccountRequest(long AccountId, string Reason);
