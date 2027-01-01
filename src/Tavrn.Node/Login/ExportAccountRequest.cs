namespace Tavrn.Node.Login;

/// <summary>Asks for a copy of everything that the Node stores about the own account.</summary>
/// <param name="Code">Confirms it, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record ExportAccountRequest(string Code);
