namespace Tavrn.Node.Accounts;

/// <summary>An invitation that nobody has used yet, as Node Admins see it.</summary>
/// <param name="Id">The stored hash of the code, from which the code cannot be read.</param>
/// <param name="Username">Set if a Node Admin created the account.</param>
/// <param name="Email">Set if the invitation was meant for an email address.</param>
/// <param name="ExpiresAt">Milliseconds since 1970, UTC.</param>
internal sealed record OpenInvite(byte[] Id, string? Username, string? Email, long ExpiresAt);
