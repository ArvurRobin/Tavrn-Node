using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>What one member may do on a Server. This is the only permission check of the Node.</summary>
/// <remarks>Checking only reads numbers that are already worked out, so it needs no new memory.</remarks>
internal sealed class MemberAccess
{
    private readonly ServerLayout _layout;
    private readonly long _timedOutUntil;

    /// <param name="account">Who the member is.</param>
    /// <param name="role">The role of the member.</param>
    /// <param name="isOwner">Whether the Server belongs to the member.</param>
    /// <param name="timedOutUntil">In milliseconds since 1970, UTC, or 0.</param>
    /// <param name="profile">What the role and the groups of the member allow.</param>
    /// <param name="layout">What the profile was worked out from.</param>
    public MemberAccess(
        AccountId account,
        RoleLayout role,
        bool isOwner,
        long timedOutUntil,
        AccessProfile profile,
        ServerLayout layout)
    {
        Account = account;
        Role = role;
        IsOwner = isOwner;
        Profile = profile;
        _timedOutUntil = timedOutUntil;
        _layout = layout;
    }

    public AccountId Account { get; }

    public RoleLayout Role { get; }

    public bool IsOwner { get; }

    public bool IsAdmin => Role.IsAdmin;

    /// <summary>What is allowed without a time-out.</summary>
    public AccessProfile Profile { get; }

    /// <summary>Checks a permission on the whole Server.</summary>
    /// <param name="permission">What someone wants to do.</param>
    /// <param name="level">From <see cref="PermissionLevels"/>.</param>
    /// <param name="now">The current time, because a time-out ends by itself.</param>
    public bool Can(Permission permission, int level, DateTimeOffset now)
    {
        return Limit(permission, Profile.GetLevel(permission), now) >= level;
    }

    /// <summary>Checks a permission in one channel.</summary>
    /// <returns>False also if the channel does not exist on this Server.</returns>
    public bool CanInChannel(long channel, Permission permission, int level, DateTimeOffset now)
    {
        return Limit(permission, Profile.GetChannelLevels(channel)[(int)permission], now) >= level;
    }

    /// <summary>Tells whether the member may know that the channel exists.</summary>
    public bool CanSee(long channel)
    {
        return _layout.IsVisible(Profile, channel);
    }

    /// <summary>Tells whether the member can read the messages in a channel. Voice channels have none.</summary>
    public bool CanRead(long channel)
    {
        return _layout.HasMessages(channel) && CanSee(channel);
    }

    /// <summary>Tells whether a channel holds only posts. Whether the member sees it is another question.</summary>
    public bool IsForum(long channel)
    {
        return _layout.IsForum(channel);
    }

    /// <summary>Tells whether there is such a channel, also if the member does not see it.</summary>
    public bool HasChannel(long channel)
    {
        return _layout.HasChannel(channel);
    }

    /// <summary>Tells whether the member may change something about a role, or about the people who have it.</summary>
    public bool StandsAbove(RoleLayout role)
    {
        return IsAdmin || role.Rank < Role.Rank;
    }

    /// <summary>Admins are never limited, also if they were in a time-out before they became Admin.</summary>
    public bool IsTimedOut(DateTimeOffset now)
    {
        return _timedOutUntil > now.ToUnixTimeMilliseconds() && !IsAdmin;
    }

    private int Limit(Permission permission, int level, DateTimeOffset now)
    {
        return IsTimedOut(now) ? Math.Min(level, PermissionRules.GetTimeOutLevel(permission)) : level;
    }
}
