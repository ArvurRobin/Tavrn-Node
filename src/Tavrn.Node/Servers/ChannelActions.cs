using Google.Protobuf.Collections;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with channels, categories and the rules of channels.</summary>
internal static class ChannelActions
{
    // These keep the list of channels below the size that one message can have.
    private const int MostChannels = 200;
    private const int MostCategories = 50;
    private const int MostRules = 100;

    public static Reply Create(ServerContext context, CreateChannelRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        ServerContext.Require(request.Kind is ChannelKind.Text or ChannelKind.Voice, ErrorCode.InvalidRequest);
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        ServerContext.Require(layout.ChannelCount < MostChannels, ErrorCode.TooMany);
        var channel = new Channel
        {
            ChannelId = (ulong)RandomId.Create(),
            Kind = request.Kind,
            Name = TidyName(request.Name),
            Topic = TidyTopic(request.Topic),
            CategoryId = CheckCategory(context, request.CategoryId),
        };

        List<long> order = ChannelStore.ListIdsInCategory(context.Connection, context.Server, channel.CategoryId);
        ChannelStore.Add(context.Connection, context.Server, channel);
        ChannelStore.SetOrder(context.Connection, context.Server, [.. order, (long)channel.ChannelId]);
        AddFirstRules(context, layout, (long)channel.ChannelId, request.Rules);

        context.Log(LoggedAction.ChannelCreated, subject: channel.Name);
        context.FinishAccessChange();
        return new Reply { CreatedId = channel.ChannelId };
    }

    public static Reply Change(ServerContext context, ChangeChannelRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsEdit);
        Channel channel = FindVisible(context, request.ChannelId);
        channel.Name = TidyName(request.Name);
        channel.Topic = TidyTopic(request.Topic);
        channel.CategoryId = CheckCategory(context, request.CategoryId);
        ChannelStore.Change(context.Connection, context.Server, channel);

        List<long> order = ChannelStore.ListIdsInCategory(context.Connection, context.Server, channel.CategoryId);
        Move(order, (long)channel.ChannelId, request.Position);
        ChannelStore.SetOrder(context.Connection, context.Server, order);

        context.Log(LoggedAction.ChannelChanged, subject: channel.Name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }

    public static Reply Delete(ServerContext context, DeleteChannelRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        Channel channel = FindVisible(context, request.ChannelId);
        ChannelStore.Remove(context.Connection, context.Server, (long)channel.ChannelId);
        MessageRemovals.AddChannel(context.Connection, context.Server, (long)channel.ChannelId);
        context.Log(LoggedAction.ChannelDeleted, subject: channel.Name);
        context.FinishAccessChange();
        return new Reply();
    }

    public static Reply CreateCategory(ServerContext context, CreateCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        string name = TidyName(request.Name);
        int count = ChannelStore.ListCategories(context.Connection, context.Server).Count;
        ServerContext.Require(count < MostCategories, ErrorCode.TooMany);

        long category = RandomId.Create();
        ChannelStore.AddCategory(context.Connection, context.Server, category, name, position: count);
        context.Log(LoggedAction.CategoryCreated, subject: name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply { CreatedId = (ulong)category };
    }

    public static Reply ChangeCategory(ServerContext context, ChangeCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsEdit);
        List<Category> categories = ChannelStore.ListCategories(context.Connection, context.Server);
        ServerContext.Require(categories.Exists(one => one.CategoryId == request.CategoryId), ErrorCode.NotFound);
        string name = TidyName(request.Name);

        List<long> order = categories.ConvertAll(one => (long)one.CategoryId);
        Move(order, (long)request.CategoryId, request.Position);
        ChannelStore.RenameCategory(context.Connection, context.Server, (long)request.CategoryId, name);
        ChannelStore.SetCategoryOrder(context.Connection, context.Server, order);
        context.Log(LoggedAction.CategoryChanged, subject: name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }

    public static Reply DeleteCategory(ServerContext context, DeleteCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        List<Category> categories = ChannelStore.ListCategories(context.Connection, context.Server);
        Category? category = categories.Find(one => one.CategoryId == request.CategoryId);
        ServerContext.Require(category is not null, ErrorCode.NotFound);

        // The channels go to the end of those without a category, in the order that they had.
        List<long> order =
        [
            .. ChannelStore.ListIdsInCategory(context.Connection, context.Server, category: 0),
            .. ChannelStore.ListIdsInCategory(context.Connection, context.Server, request.CategoryId),
        ];
        ChannelStore.RemoveCategory(context.Connection, context.Server, (long)request.CategoryId);
        ChannelStore.SetOrder(context.Connection, context.Server, order);
        categories.Remove(category!);
        ChannelStore.SetCategoryOrder(
            context.Connection,
            context.Server,
            categories.ConvertAll(one => (long)one.CategoryId));
        context.Log(LoggedAction.CategoryDeleted, subject: category!.Name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }

    public static Reply ListRules(ServerContext context, ListChannelRulesRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsAssign);
        long channel = (long)FindVisible(context, request.ChannelId).ChannelId;
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        IEnumerable<ChannelRule> rules = ChannelStore.ListRuleTargets(context.Connection, context.Server, channel)
            .Select(target => Describe(target, layout.FindRule(channel, target)!));
        return new Reply { ChannelRuleList = new ChannelRuleList { Rules = { rules } } };
    }

    public static Reply SetRule(ServerContext context, SetChannelRuleRequest request)
    {
        context.Require(Permission.RolesAndGroups, PermissionLevels.RolesAndGroupsChange);
        Channel channel = FindVisible(context, request.ChannelId);
        long id = (long)channel.ChannelId;
        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        (RuleTarget target, byte[] levels) = ReadRule(context, layout, request.Rule);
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

    /// <summary>Puts one entry at another place of a list. Places behind the end count as the end.</summary>
    public static void Move(List<long> order, long entry, uint place)
    {
        order.Remove(entry);
        order.Insert((int)Math.Min(place, (uint)order.Count), entry);
    }

    /// <summary>Returns a channel, unless the member must not know that it exists.</summary>
    private static Channel FindVisible(ServerContext context, ulong id)
    {
        Channel? channel = context.Access.CanSee((long)id)
            ? ChannelStore.Find(context.Connection, context.Server, (long)id)
            : null;
        ServerContext.Require(channel is not null, ErrorCode.NotFound);
        return channel!;
    }

    private static string TidyName(string entered)
    {
        string? name = EnteredText.TidyName(entered);
        ServerContext.Require(name is not null, ErrorCode.InvalidText);
        return name!;
    }

    private static string TidyTopic(string entered)
    {
        string? topic = EnteredText.TidyText(entered, EnteredText.LongestTopic);
        ServerContext.Require(topic is not null, ErrorCode.InvalidText);
        return topic!;
    }

    private static ulong CheckCategory(ServerContext context, ulong category)
    {
        ServerContext.Require(
            category == 0
                || ChannelStore.ListCategories(context.Connection, context.Server)
                    .Exists(one => one.CategoryId == category),
            ErrorCode.NotFound);
        return category;
    }

    /// <summary>
    /// Adds the rules that a new channel starts with. They can give what the member may do on the whole Server, because
    /// nobody had anything in this channel before.
    /// </summary>
    private static void AddFirstRules(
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
            (RuleTarget target, byte[] levels) = ReadRule(context, layout, rule);
            ServerContext.Require(targets.Add(target), ErrorCode.InvalidRequest);
            ServerContext.Require(
                Levels.CanGive(new byte[PermissionRules.ChannelCount], Levels.ReplaceNotSet(levels), own),
                ErrorCode.NotAllowed);
            ChannelStore.SetRule(context.Connection, context.Server, channel, target, levels);
        }
    }

    /// <summary>Reads a rule from a request, and checks whether the member may decide about its target.</summary>
    private static (RuleTarget Target, byte[] Levels) ReadRule(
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
