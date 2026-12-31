namespace Tavrn.Node.Login;

/// <summary>Shows that the new email address belongs to the owner of the account.</summary>
/// <param name="Ticket">From <see cref="PreparedEmail"/>.</param>
/// <param name="EmailCode">From the email.</param>
internal sealed record ConfirmEmailRequest(byte[] Ticket, string EmailCode);
