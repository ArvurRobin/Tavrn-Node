using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>
/// What someone may do on a Server and in each of its channels, fully worked out. Members with the same role and the
/// same groups share one profile, so a large Server needs only a few of them.
/// </summary>
internal sealed class AccessProfile
{
    private readonly byte[] _serverLevels;

    // Shared by all profiles of the Server, sorted.
    private readonly long[] _channels;

    // The levels of all channels in one piece, in the order of the channels.
    private readonly byte[] _channelLevels;

    /// <param name="serverLevels">The levels on the whole Server, of all permissions.</param>
    /// <param name="channels">The IDs of the channels, sorted.</param>
    /// <param name="channelLevels">
    /// For each channel, in the same order, the levels of the permissions that channels can have.
    /// </param>
    public AccessProfile(byte[] serverLevels, long[] channels, byte[] channelLevels)
    {
        _serverLevels = serverLevels;
        _channels = channels;
        _channelLevels = channelLevels;
    }

    public ReadOnlySpan<byte> ServerLevels => _serverLevels;

    public ReadOnlySpan<long> Channels => _channels;

    public int GetLevel(Permission permission)
    {
        return _serverLevels[(int)permission];
    }

    /// <summary>Returns the levels in one channel. All are the lowest if the channel does not exist.</summary>
    public ReadOnlySpan<byte> GetChannelLevels(long channel)
    {
        int place = Array.BinarySearch(_channels, channel);
        return place < 0
            ? NoLevels
            : _channelLevels.AsSpan(place * PermissionRules.ChannelCount, PermissionRules.ChannelCount);
    }

    /// <summary>
    /// Tells whether a change only gives away what its author has: nowhere does it raise a level above the author's
    /// own.
    /// </summary>
    /// <param name="before">What someone could do until now.</param>
    /// <param name="after">What the same person can do then.</param>
    public bool CanGive(AccessProfile before, AccessProfile after)
    {
        if (!Levels.CanGive(before._serverLevels, after._serverLevels, _serverLevels))
        {
            return false;
        }

        foreach (long channel in after._channels)
        {
            if (!Levels.CanGive(
                before.GetChannelLevels(channel),
                after.GetChannelLevels(channel),
                GetChannelLevels(channel)))
            {
                return false;
            }
        }

        return true;
    }

    private static ReadOnlySpan<byte> NoLevels => [0, 0, 0, 0, 0, 0, 0, 0, 0];
}
