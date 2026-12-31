namespace Tavrn.Node.Login;

/// <summary>Chooses a new username.</summary>
/// <param name="NewUsername">Must follow the rules in <see cref="Accounts.Username"/>.</param>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record ChangeUsernameRequest(string NewUsername, string Code);
