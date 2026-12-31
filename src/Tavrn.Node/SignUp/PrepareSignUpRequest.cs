namespace Tavrn.Node.SignUp;

/// <summary>Second step: asks for an authenticator secret.</summary>
/// <param name="InviteCode">Empty without an invitation.</param>
/// <param name="Username">Checked already here, so nobody sets up an authenticator for a name they cannot have.</param>
internal sealed record PrepareSignUpRequest(string InviteCode, string Username);
