using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>An authenticator that will replace the current one once it is confirmed.</summary>
/// <param name="Authenticator">For the authenticator app.</param>
/// <param name="Ticket">Comes back with the next step, see <see cref="AuthenticatorTicket"/>.</param>
internal sealed record NewAuthenticator(PreparedAuthenticator Authenticator, byte[] Ticket);
