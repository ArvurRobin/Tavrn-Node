namespace Tavrn.Node.Login;

/// <summary>Replaces the authenticator.</summary>
/// <param name="Ticket">From <see cref="NewAuthenticator"/>.</param>
/// <param name="NewCode">Shows that the new authenticator works.</param>
/// <param name="Code">
/// Confirms the change with the current authenticator, or with a backup code if that one is lost.
/// </param>
internal sealed record ChangeAuthenticatorRequest(byte[] Ticket, string NewCode, string Code);
