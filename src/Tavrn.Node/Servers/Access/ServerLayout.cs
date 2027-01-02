using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers.Access;

/// <summary>
/// The roles, groups and channels of a Server with their levels, as they were at one moment. It works out what someone
/// with a certain role and certain groups may do.
/// </summary>
internal sealed class ServerLayout
{
    private readonly Dictionary<long, RoleLayout> _roles;
    private readonly Dictionary<long, byte[]> _groups;

    private readonly SortedList<long, ChannelKind> _channels;
    private readonly long[] _channelIds;
    private readonly Dictionary<(long Channel, RuleTarget Target), byte[]> _rules;

    /// <param name="roles">All roles of the Server.</param>
    /// <param name="groups">The levels of each group on the whole Server.</param>
    /// <param name="channels">All channels and their kinds.</param>
    /// <param name="rules">The rules of the channels. Unset permissions have <see cref="Levels.NotSet"/>.</param>
    public ServerLayout(
        Dictionary<long, RoleLayout> roles,
        Dictionary<long, byte[]> groups,
        SortedList<long, ChannelKind> channels,
        Dictionary<(long Channel, RuleTarget Target), byte[]> rules)
    {
        _roles = roles;
        _groups = groups;
        _channels = channels;
        _channelIds = [.. channels.Keys];
        _rules = rules;
    }

    /// <summary>The role that everyone starts with.</summary>
    public RoleLayout UserRole => _roles.Values.First(role => role.Kind == RoleKind.User);

    public RoleLayout AdminRole => _roles.Values.First(role => role.IsAdmin);

    public int RoleCount => _roles.Count;

    public int GroupCount => _groups.Count;

    public int ChannelCount => _channelIds.Length;

    public RoleLayout? FindRole(long role)
    {
        return _roles.GetValueOrDefault(role);
    }

    /// <summary>Returns the levels of a group on the whole Server, or nothing if it does not exist.</summary>
    public byte[]? FindGroup(long group)
    {
        return _groups.GetValueOrDefault(group);
    }

    public bool HasChannel(long channel)
    {
        return _channels.ContainsKey(channel);
    }

    /// <summary>Tells whether a channel has messages, either in itself or in the posts of a forum.</summary>
    public bool HasMessages(long channel)
    {
        return _channels.TryGetValue(channel, out ChannelKind kind) && kind != ChannelKind.Voice;
    }

    public bool IsForum(long channel)
    {
        return _channels.TryGetValue(channel, out ChannelKind kind) && kind == ChannelKind.Forum;
    }

    /// <summary>Tells whether someone with this profile sees the channel at all.</summary>
    public bool IsVisible(AccessProfile profile, long channel)
    {
        if (!_channels.TryGetValue(channel, out ChannelKind kind))
        {
            return false;
        }

        Permission needed = kind == ChannelKind.Voice ? Permission.Voice : Permission.Messages;
        return profile.GetChannelLevels(channel)[(int)needed] > 0;
    }

    /// <summary>Returns the rule of a channel for someone, or nothing if there is none.</summary>
    public byte[]? FindRule(long channel, RuleTarget target)
    {
        return _rules.GetValueOrDefault((channel, target));
    }

    /// <summary>
    /// Works out a profile. This is the only place that knows the order of the settings. In each channel, the first of
    /// these that is set counts: the rule for the account, the highest rule of its groups, the rule of its role, the
    /// highest level of its role and its groups on the whole Server.
    /// </summary>
    public AccessProfile CreateProfile(RoleLayout role, IReadOnlyList<long> groups, AccountId account)
    {
        if (role.IsAdmin)
        {
            return CreateAdminProfile();
        }

        byte[] serverLevels = [.. role.Levels];
        foreach (long group in groups)
        {
            Levels.Raise(serverLevels, _groups[group]);
        }

        byte[] channelLevels = new byte[_channelIds.Length * PermissionRules.ChannelCount];
        Span<byte> groupRules = stackalloc byte[PermissionRules.ChannelCount];
        for (int i = 0; i < _channelIds.Length; i++)
        {
            long channel = _channelIds[i];
            Span<byte> levels = channelLevels.AsSpan(i * PermissionRules.ChannelCount, PermissionRules.ChannelCount);
            serverLevels.AsSpan(0, PermissionRules.ChannelCount).CopyTo(levels);

            // From the weakest to the strongest, so that each overwrites the one before.
            Overwrite(levels, FindRule(channel, new RuleTarget(RuleTargetKind.Role, role.Id)));
            CombineGroupRules(groupRules, channel, groups);
            Overwrite(levels, groupRules);
            Overwrite(levels, FindRule(channel, new RuleTarget(RuleTargetKind.Account, account.Value)));
        }

        return new AccessProfile(serverLevels, _channelIds, channelLevels);
    }

    /// <summary>
    /// Works out what a role gives to its members. Together with the same for the time after a change, it shows what
    /// the change gives away.
    /// </summary>
    public AccessProfile CreateProfileOfRole(RoleLayout role)
    {
        return CreateProfile(role, [], default);
    }

    /// <summary>The same for a group. Its members are seen as normal users.</summary>
    /// <param name="group">A group that does not exist gives nothing.</param>
    public AccessProfile CreateProfileOfGroup(long group)
    {
        return CreateProfile(UserRole, _groups.ContainsKey(group) ? [group] : [], default);
    }

    /// <summary>Tells whether any channel has a rule only for this account.</summary>
    public bool HasOwnRules(AccountId account)
    {
        var target = new RuleTarget(RuleTargetKind.Account, account.Value);
        return _rules.Keys.Any(key => key.Target == target);
    }

    private static void Overwrite(Span<byte> levels, ReadOnlySpan<byte> rule)
    {
        for (int i = 0; i < rule.Length; i++)
        {
            if (rule[i] != Levels.NotSet)
            {
                levels[i] = rule[i];
            }
        }
    }

    private void CombineGroupRules(Span<byte> combined, long channel, IReadOnlyList<long> groups)
    {
        combined.Fill(Levels.NotSet);
        foreach (long group in groups)
        {
            ReadOnlySpan<byte> rule = FindRule(channel, new RuleTarget(RuleTargetKind.Group, group));
            for (int i = 0; i < rule.Length; i++)
            {
                if (rule[i] != Levels.NotSet && (combined[i] == Levels.NotSet || rule[i] > combined[i]))
                {
                    combined[i] = rule[i];
                }
            }
        }
    }

    private AccessProfile CreateAdminProfile()
    {
        byte[] channelLevels = new byte[_channelIds.Length * PermissionRules.ChannelCount];
        for (int i = 0; i < _channelIds.Length; i++)
        {
            Levels.Highest.AsSpan(0, PermissionRules.ChannelCount)
                .CopyTo(channelLevels.AsSpan(i * PermissionRules.ChannelCount));
        }

        return new AccessProfile(Levels.Highest, _channelIds, channelLevels);
    }
}
