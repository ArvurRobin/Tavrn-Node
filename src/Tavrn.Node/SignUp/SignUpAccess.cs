using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.SignUp;

/// <summary>The answer to whether someone may sign up.</summary>
/// <param name="Error">The reason if not.</param>
/// <param name="Code">The code of the invitation, or nothing if the person came without one.</param>
/// <param name="Invite">The invitation that belongs to the code.</param>
internal sealed record SignUpAccess(SignUpError Error, OneTimeCode? Code = null, NodeInvite? Invite = null);
