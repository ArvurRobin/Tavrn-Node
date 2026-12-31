using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>The code is on its way to the new email address.</summary>
/// <param name="Ticket">Comes back with the code, see <see cref="EmailTicket"/>.</param>
internal sealed record PreparedEmail(byte[] Ticket);
