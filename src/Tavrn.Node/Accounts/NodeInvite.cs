namespace Tavrn.Node.Accounts;

/// <summary>A valid invitation to get an account on the Node.</summary>
/// <param name="Username">
/// Set if a Node Admin created the account. The person cannot choose another name then.
/// </param>
internal sealed record NodeInvite(string? Username);
