namespace Tavrn.Node.Login;

/// <summary>Logs out other devices.</summary>
/// <param name="SessionId">Which one, or nothing for all except the one that asks.</param>
/// <param name="Code">Confirms the change, see <see cref="Accounts.SecondFactor"/>.</param>
internal sealed record EndSessionsRequest(long? SessionId, string Code);
