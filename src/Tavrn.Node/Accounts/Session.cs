namespace Tavrn.Node.Accounts;

/// <summary>Someone who is logged in on a device.</summary>
/// <param name="Id">A random number that names this session. It is no secret, unlike its key.</param>
/// <param name="Account">Who it is.</param>
/// <param name="Username">The current name of the account.</param>
/// <param name="IsNodeAdmin">Whether the account runs the Node, as of this moment.</param>
/// <param name="LastUsedAt">Milliseconds since 1970, UTC. Only exact to the day.</param>
internal sealed record Session(long Id, AccountId Account, string Username, bool IsNodeAdmin, long LastUsedAt);
