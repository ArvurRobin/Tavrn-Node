namespace Tavrn.Node.Administration;

/// <summary>Creates an invitation for one person.</summary>
/// <param name="Username">Creates the account under this name. Empty lets the person choose.</param>
internal sealed record CreateInviteRequest(string Username);
