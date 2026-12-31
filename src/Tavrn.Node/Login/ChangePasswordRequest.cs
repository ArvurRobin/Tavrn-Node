namespace Tavrn.Node.Login;

/// <summary>Chooses a new password.</summary>
/// <param name="NewPassword">In the Unicode form NFC.</param>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record ChangePasswordRequest(string NewPassword, string Code);
