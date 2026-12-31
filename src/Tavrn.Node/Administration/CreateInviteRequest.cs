namespace Tavrn.Node.Administration;

/// <summary>Creates an invitation for one person.</summary>
/// <param name="Username">Creates the account under this name. Empty lets the person choose.</param>
/// <param name="Email">Sends the invitation to this address. Empty shows the link to the Node Admin instead.</param>
internal sealed record CreateInviteRequest(string Username, string Email);
