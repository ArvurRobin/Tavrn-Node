using Google.Protobuf.Collections;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with the rules that only count in one channel.</summary>
internal static class ChannelRuleActions
{
    private const int MostRules = 100;

    public static Reply List(ServerContext context, ListChannelRulesRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsAssign);
        long channel = (long)ChannelActions.FindVisible(context, request.ChannelId).ChannelId;
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        IEnumerable<ChannelRule> rules = ChannelStore.ListRuleTargets(context.Connection, context.Server, channel)
            .Select(target => Describe(target, layout.FindRule(channel, target)!));
        return new Reply { ChannelRuleList = new ChannelRuleList { Rules = { rules } } };
    }

    public static Reply Set(ServerContext context, SetChannelRuleRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsChange);
        Channel channel = ChannelActions.FindVisible(context, request.ChannelId);
        long id = (long)channel.ChannelId;
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        (RuleTarget target, byte[] levels) = Read(context, layout, request.Rule);
        List<RuleTarget> targets = ChannelStore.ListRuleTargets(context.Connection, context.Server, id);
        ServerContext.Require(targets.Contains(target) || targets.Count < MostRules, ErrorCode.TooMany);

        // The rule itself cannot contain more than the member has, whoever it concerns today. Apart from that, removing
        // a rule can also give something back.
        byte[] before = layout.FindRule(id, target) is byte[] known
            ? Levels.ReplaceNotSet(known)
            : new byte[PermissionRules.ChannelCount];
        ServerContext.Require(
            Levels.CanGive(before, Levels.ReplaceNotSet(levels), context.Access.Profile.GetChannelLevels(id)),
            ErrorCode.NotAllowed);
        ChannelStore.SetRule(context.Connection, context.Server, id, target, levels);
        context.RequireOwnRights(
            CreateProfile(context, layout, target),
            CreateProfile(context, context.ReadLayoutAgain(), target));
        context.RequireNoOwnGain();
        context.Log(
            LoggedAction.ChannelRuleChanged,
            target.Kind == RuleTargetKind.Account ? new AccountId(target.Id) : null,
            channel.Name);
        context.FinishAccessChange();
        return new Reply();
    }

    /// <summary>
    /// Adds the rules that a new channel starts with. They can give what the member may do on the whole Server, because
    /// nobody had anything in this channel before.
    /// </summary>
    public static void AddFirst(
        ServerContext context,
        ServerLayout layout,
        long channel,
        RepeatedField<ChannelRule> rules)
    {
        if (rules.Count == 0)
        {
            return;
        }

        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsChange);
        ServerContext.Require(rules.Count <= MostRules, ErrorCode.TooMany);
        var targets = new HashSet<RuleTarget>(rules.Count);
        ReadOnlySpan<byte> own = context.Access.Profile.ServerLevels[..PermissionRules.ChannelCount];
        foreach (ChannelRule rule in rules)
        {
            (RuleTarget target, byte[] levels) = Read(context, layout, rule);
            ServerContext.Require(targets.Add(target), ErrorCode.InvalidRequest);
            ServerContext.Require(
                Levels.CanGive(new byte[PermissionRules.ChannelCount], Levels.ReplaceNotSet(levels), own),
                ErrorCode.NotAllowed);
            ChannelStore.SetRule(context.Connection, context.Server, channel, target, levels);
        }
    }

    /// <summary>Reads a rule from a request, and checks whether the member may decide about its target.</summary>
    private static (RuleTarget Target, byte[] Levels) Read(
        ServerContext context,
        ServerLayout layout,
        ChannelRule? rule)
    {
        byte[]? levels = rule is null
            ? null
            : Levels.TryRead(rule.Levels, PermissionRules.ChannelCount, Levels.NotSet);
        ServerContext.Require(levels is not null, ErrorCode.InvalidRequest);
        RuleTarget target = rule!.TargetCase switch
        {
            ChannelRule.TargetOneofCase.RoleId => new RuleTarget(RuleTargetKind.Role, (long)rule.RoleId),
            ChannelRule.TargetOneofCase.GroupId => new RuleTarget(RuleTargetKind.Group, (long)rule.GroupId),
            ChannelRule.TargetOneofCase.AccountId => new RuleTarget(RuleTargetKind.Account, (long)rule.AccountId),
            _ => throw new RefusedException(ErrorCode.InvalidRequest),
        };

        switch (target.Kind)
        {
            case RuleTargetKind.Role:
                RoleLayout? role = layout.FindRole(target.Id);
                ServerContext.Require(role is not null, ErrorCode.NotFound);

                // Admins may do everything in every channel, so a rule for them would mean nothing.
                ServerContext.Require(!role!.IsAdmin, ErrorCode.InvalidRequest);
                ServerContext.Require(context.Access.StandsAbove(role), ErrorCode.NotAllowed);
                break;

            case RuleTargetKind.Group:
                ServerContext.Require(layout.FindGroup(target.Id) is not null, ErrorCode.NotFound);
                break;

            default:
                MemberActions.FindManageable(context, (ulong)target.Id);
                break;
        }

        return (target, levels!);
    }

    private static AccessProfile CreateProfile(ServerContext context, ServerLayout layout, RuleTarget target)
    {
        return target.Kind switch
        {
            RuleTargetKind.Role => layout.CreateProfileOfRole(layout.FindRole(target.Id)!),
            RuleTargetKind.Group => layout.CreateProfileOfGroup(target.Id),
            _ => MemberActions.CreateProfile(context, layout, new AccountId(target.Id)),
        };
    }

    private static ChannelRule Describe(RuleTarget target, byte[] levels)
    {
        var rule = new ChannelRule { Levels = { Levels.Describe(levels) } };
        switch (target.Kind)
        {
            case RuleTargetKind.Role:
                rule.RoleId = (ulong)target.Id;
                break;

            case RuleTargetKind.Group:
                rule.GroupId = (ulong)target.Id;
                break;

            default:
                rule.AccountId = (ulong)target.Id;
                break;
        }

        return rule;
    }
}
