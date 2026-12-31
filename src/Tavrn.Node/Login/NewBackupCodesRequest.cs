namespace Tavrn.Node.Login;

/// <summary>Replaces all backup codes.</summary>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record NewBackupCodesRequest(string Code);
