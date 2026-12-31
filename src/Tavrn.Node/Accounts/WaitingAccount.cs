namespace Tavrn.Node.Accounts;

/// <summary>An account that a Node Admin still has to approve.</summary>
/// <param name="AccountId">The number of the account, see <see cref="Accounts.AccountId"/>.</param>
/// <param name="Username">The name that the person has chosen.</param>
/// <param name="CreatedAt">Milliseconds since 1970, UTC.</param>
internal sealed record WaitingAccount(long AccountId, string Username, long CreatedAt);
