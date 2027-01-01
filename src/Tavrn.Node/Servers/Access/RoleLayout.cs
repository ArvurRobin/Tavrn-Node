using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>What the permission check needs to know about a role.</summary>
/// <param name="Id">The ID of the role.</param>
/// <param name="Kind">Whether it is built in.</param>
/// <param name="Rank">Higher stands above lower. Two roles of a Server never have the same.</param>
/// <param name="Levels">What its members may do on the whole Server.</param>
internal sealed record RoleLayout(long Id, RoleKind Kind, long Rank, byte[] Levels)
{
    /// <summary>The rank of the User role. Created roles start above it.</summary>
    public const long UserRank = 0;

    /// <summary>The rank of the Admin role, which no created role reaches.</summary>
    public const long AdminRank = 1_000_000;

    public bool IsAdmin => Kind == RoleKind.Admin;
}
