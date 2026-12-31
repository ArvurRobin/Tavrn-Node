namespace Tavrn.Node.SignUp;

/// <summary>First step: asks whether and how this person can sign up.</summary>
/// <param name="InviteCode">Empty without an invitation.</param>
internal sealed record StartSignUpRequest(string InviteCode);
