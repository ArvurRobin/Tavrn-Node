namespace Tavrn.Node.Servers;

/// <summary>A time in which a member can only read and listen.</summary>
/// <param name="Reason">The member sees it.</param>
/// <param name="EndsAt">In milliseconds since 1970, UTC.</param>
internal sealed record TimeOut(string Reason, long EndsAt);
