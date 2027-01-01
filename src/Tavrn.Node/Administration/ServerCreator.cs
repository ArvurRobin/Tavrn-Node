namespace Tavrn.Node.Administration;

/// <summary>An account that may create Servers.</summary>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
/// <param name="Username">Its current name.</param>
internal sealed record ServerCreator(long AccountId, string Username);
