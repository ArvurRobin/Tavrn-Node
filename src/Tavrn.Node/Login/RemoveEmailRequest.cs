namespace Tavrn.Node.Login;

/// <summary>Deletes the email address of the own account.</summary>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record RemoveEmailRequest(string Code);
