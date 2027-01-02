namespace Tavrn.Node.Administration;

/// <summary>A Server as Node Admins see it. They do not see what happens on it.</summary>
/// <param name="ServerId">See <see cref="Protocol.ServerId"/>.</param>
/// <param name="Name">Part of its address.</param>
/// <param name="DisplayName">What people see.</param>
/// <param name="IsListed">Whether everyone on the Node can find it.</param>
/// <param name="Owner">The username of the Owner.</param>
/// <param name="Members">How many members it has.</param>
/// <param name="StoredBytes">How much storage its files take.</param>
/// <param name="SuspensionReason">Nothing unless it is suspended.</param>
/// <param name="DeletedAt">Nothing unless it is in the archive. Milliseconds since 1970, UTC.</param>
/// <param name="Limits">Where it has other limits than all others.</param>
internal sealed record ServerSummary(
    string ServerId,
    string Name,
    string DisplayName,
    bool IsListed,
    string Owner,
    long Members,
    long StoredBytes,
    string? SuspensionReason,
    long? DeletedAt,
    IReadOnlyList<ServerLimit> Limits);
