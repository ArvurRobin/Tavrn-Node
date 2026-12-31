using Tavrn.Node.Accounts;

namespace Tavrn.Node.SignUp;

/// <summary>What the person needs for the last step.</summary>
/// <param name="Authenticator">For the authenticator app.</param>
/// <param name="Ticket">Comes back with the last step, see <see cref="AuthenticatorTicket"/>.</param>
internal sealed record PreparedSignUp(PreparedAuthenticator Authenticator, byte[] Ticket);
