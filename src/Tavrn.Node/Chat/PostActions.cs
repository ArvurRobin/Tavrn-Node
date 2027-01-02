using Google.Protobuf.Collections;
using Tavrn.Node.Events;
using Tavrn.Node.Reports;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Chat;

/// <summary>
/// What members do with the posts of forums. Each post is a thread, so answers, new titles and deleting work through
/// <see cref="MessageActions"/> and <see cref="ThreadActions"/>.
/// </summary>
internal static class PostActions
{
    private const int MostTagsPerPost = 5;

    // Smaller than a page of messages, because each post also brings its first message.
    private const int PostsPerPage = 25;

    /// <summary>Saves a new post together with its first message.</summary>
    public static Reply Create(ServerContext context, CreatePostRequest request)
    {
        long forum = (long)request.ChannelId;
        RequireForum(context, forum);
        context.RequireInChannel(forum, Permission.ThreadsAndPolls, PermissionLevels.ThreadsAndPollsCreate);
        string title = ThreadActions.CheckName(request.Title);
        List<ulong> tags = CheckTags(context, forum, request.TagIds);

        // The post comes first, because no message can be in a thread that does not exist. If the message is refused,
        // nothing of this is saved.
        var post = new ThreadRow(RandomId.Create(), forum, Message: 0, title, context.Account);
        ThreadStore.Add(context.Connection, context.Server, post);
        PostStore.SetTags(context.Connection, context.Server, post.Id, tags);
        context.Announce(EventKind.ThreadChanged, post.Id);
        long message = MessageActions.Add(context, new Place(forum, post.Id), ReadFirstMessage(request));
        PostStore.SetFirstMessage(context.Connection, context.Server, post.Id, message);

        // Like in other channels, whoever writes has seen what was there before.
        ReadMarkerStore.Set(
            context.Connection,
            context.Server,
            context.Account,
            new Place(forum, Thread: 0),
            message);
        return new Reply { CreatedId = (ulong)post.Id };
    }

    public static Reply SetTags(ServerContext context, SetPostTagsRequest request)
    {
        ThreadRow post = ThreadActions.FindReadable(context, request.ThreadId);
        ServerContext.Require(context.Access.IsForum(post.Channel), ErrorCode.InvalidRequest);
        ThreadActions.RequireChange(context, post);
        List<ulong> tags = CheckTags(context, post.Channel, request.TagIds);
        PostStore.SetTags(context.Connection, context.Server, post.Id, tags);
        if (post.Creator != context.Account)
        {
            context.Log(LoggedAction.PostTagsChanged, post.Creator, post.Name);
        }

        context.Announce(EventKind.ThreadChanged, post.Id);
        return new Reply();
    }

    public static Reply List(ServerContext context, ListPostsRequest request)
    {
        long forum = (long)request.ChannelId;
        RequireForum(context, forum);
        var query = new PostQuery(
            forum,
            CheckTags(context, forum, request.TagIds),
            IsNewestFirst: request.Order == PostOrder.Newest,
            MessageActions.ReadLimit(request.BeforeMessageId));

        // One more than shown, which tells whether there are more.
        List<Thread> threads = ThreadStore.ListPosts(context.Connection, context.Server, query, PostsPerPage + 1);
        var list = new PostList { HasMore = threads.Count > PostsPerPage };
        threads = [.. threads.Take(PostsPerPage)];
        Dictionary<ulong, Message> messages = MessageReader.ReadAll(
            context.Connection,
            context.Server,
            context.Account,
            threads.Select(thread => thread.MessageId));
        list.Posts.AddRange(threads.Select(thread => new Post
        {
            Thread = thread,
            FirstMessage = messages.GetValueOrDefault(thread.MessageId),
        }));
        return new Reply { PostList = list };
    }

    /// <summary>
    /// Checks whether the member may delete a post: as its author until someone has answered, or as a moderator.
    /// </summary>
    /// <returns>The reason, which is empty for an own post.</returns>
    public static string CheckDeletion(ServerContext context, ThreadRow post, string entered)
    {
        if (post.Creator == context.Account && !PostStore.HasAnswers(context.Connection, context.Server, post))
        {
            return "";
        }

        string reason = ThreadActions.CheckModeration(context, post, entered);
        if (post.Creator != context.Account)
        {
            // Like for a single message, because the post is one.
            string forum = MessageActions.FindChannelName(context, post.Channel);
            Notices.Add(
                context.Connection,
                post.Creator,
                new NewNotice(NoticeKind.MessageDeleted, context.Server, forum, reason),
                context.Now);
        }

        return reason;
    }

    private static void RequireForum(ServerContext context, long channel)
    {
        context.RequireReadable(channel);
        ServerContext.Require(context.Access.IsForum(channel), ErrorCode.InvalidRequest);
    }

    private static List<ulong> CheckTags(ServerContext context, long forum, RepeatedField<ulong> entered)
    {
        if (entered.Count == 0)
        {
            return [];
        }

        ServerContext.Require(entered.Count <= MostTagsPerPost, ErrorCode.TooMany);
        List<ulong> tags = [.. entered.Distinct()];
        List<ForumTag> known = ForumTagStore.List(context.Connection, context.Server, forum);
        ServerContext.Require(tags.TrueForAll(tag => known.Exists(one => one.TagId == tag)), ErrorCode.NotFound);
        return tags;
    }

    private static SendMessageRequest ReadFirstMessage(CreatePostRequest request)
    {
        return new SendMessageRequest
        {
            Text = request.Text,
            Poll = request.Poll,
            UploadIds = { request.UploadIds },
            ItemId = request.ItemId,
        };
    }
}
