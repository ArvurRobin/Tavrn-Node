using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.SignUp;

/// <summary>The answer to whether someone may sign up.</summary>
/// <param name="Error">The reason if not.</param>
/// <param name="Code">The code of the invitation, or nothing if the person came without one.</param>
/// <param name="Invite">The invitation to the Node that belongs to the code.</param>
/// <param name="Server">The Server, if the code is an invitation to one.</param>
internal sealed record SignUpAccess(
    SignUpError Error,
    OneTimeCode? Code = null,
    NodeInvite? Invite = null,
    InvitingServer? Server = null)
{
    /// <summary>Whether someone has invited the person. Everyone else comes through open sign-up.</summary>
    public bool IsInvited => Invite is not null || Server is { IsJoined: true };
}
