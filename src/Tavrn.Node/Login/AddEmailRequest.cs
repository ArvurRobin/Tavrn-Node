namespace Tavrn.Node.Login;

/// <summary>Asks for a code at a new email address, which replaces the current one once it is confirmed.</summary>
/// <param name="Email">The new address.</param>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record AddEmailRequest(string Email, string Code);
