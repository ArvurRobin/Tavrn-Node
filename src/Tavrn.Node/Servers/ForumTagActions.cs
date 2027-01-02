using Google.Protobuf.Collections;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with the tags that a forum offers for its posts.</summary>
internal static class ForumTagActions
{
    private const int MostTags = 20;
    private const int LongestName = 30;

    /// <summary>Replaces the whole list, so that one request can add, rename, sort and remove.</summary>
    public static Reply Set(ServerContext context, SetForumTagsRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsEdit);
        Channel channel = ChannelActions.FindVisible(context, request.ChannelId);
        ServerContext.Require(channel.Kind == ChannelKind.Forum, ErrorCode.InvalidRequest);
        long forum = (long)channel.ChannelId;
        List<ForumTag> before = ForumTagStore.List(context.Connection, context.Server, forum);
        List<ForumTag> after = Check(before, request.Tags);

        foreach (ForumTag tag in before.Where(tag => !after.Exists(one => one.TagId == tag.TagId)))
        {
            ForumTagStore.Remove(context.Connection, context.Server, (long)tag.TagId);
        }

        foreach ((int position, ForumTag tag) in after.Index())
        {
            ForumTagStore.Set(context.Connection, context.Server, forum, tag, position);
        }

        context.Log(LoggedAction.ChannelChanged, subject: channel.Name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }

    /// <returns>The new list, in which every tag has an ID.</returns>
    private static List<ForumTag> Check(List<ForumTag> before, RepeatedField<ForumTag> entered)
    {
        ServerContext.Require(entered.Count <= MostTags, ErrorCode.TooMany);
        var ids = new HashSet<ulong>(entered.Count);
        var names = new HashSet<string>(entered.Count, StringComparer.OrdinalIgnoreCase);
        var tags = new List<ForumTag>(entered.Count);
        foreach (ForumTag tag in entered)
        {
            string? name = EnteredText.TidyName(tag.Name, LongestName);
            ServerContext.Require(name is not null, ErrorCode.InvalidText);
            ServerContext.Require(names.Add(name!), ErrorCode.NameTaken);
            bool isNew = tag.TagId == 0;
            ServerContext.Require(isNew || before.Exists(one => one.TagId == tag.TagId), ErrorCode.NotFound);
            ulong id = isNew ? (ulong)RandomId.Create() : tag.TagId;
            ServerContext.Require(ids.Add(id), ErrorCode.InvalidRequest);
            tags.Add(new ForumTag { TagId = id, Name = name });
        }

        return tags;
    }
}
