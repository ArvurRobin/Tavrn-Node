namespace Tavrn.Node.Servers.Access;

/// <summary>What the database knows about a member.</summary>
/// <param name="Role">The ID of the role.</param>
/// <param name="IsOwner">Whether the Server belongs to the member.</param>
/// <param name="TimedOutUntil">In milliseconds since 1970, UTC. Can be over, and is 0 if there was none.</param>
internal sealed record MemberRow(long Role, bool IsOwner, long TimedOutUntil);
