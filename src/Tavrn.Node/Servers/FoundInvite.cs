namespace Tavrn.Node.Servers;

/// <summary>An invitation that someone has the code of.</summary>
/// <param name="Server">Where it leads.</param>
/// <param name="Invite">Its ID on that Server.</param>
internal sealed record FoundInvite(ServerNumber Server, long Invite);
