namespace Tavrn.Node.SignUp;

/// <summary>The Server that an invitation leads to.</summary>
/// <param name="DisplayName">What people see.</param>
/// <param name="Rules">New members accept them. Empty if there are none.</param>
/// <param name="IsJoined">
/// Whether the new account joins the Server at once. Otherwise the person uses the invitation again in the app.
/// </param>
internal sealed record InvitingServer(string DisplayName, string Rules, bool IsJoined);
