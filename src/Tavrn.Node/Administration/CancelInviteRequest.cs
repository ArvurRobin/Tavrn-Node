namespace Tavrn.Node.Administration;

/// <summary>Makes an unused invitation worthless.</summary>
/// <param name="Id">From <see cref="Accounts.OpenInvite"/>.</param>
internal sealed record CancelInviteRequest(byte[] Id);
