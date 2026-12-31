namespace Tavrn.Node.Login;

/// <summary>Deletes the own account, see <see cref="Accounts.AccountArchive"/>.</summary>
/// <param name="DeletesMessages">
/// True deletes everything the person has written as well. False keeps it without the name.
/// </param>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record DeleteAccountRequest(bool DeletesMessages, string Code);
