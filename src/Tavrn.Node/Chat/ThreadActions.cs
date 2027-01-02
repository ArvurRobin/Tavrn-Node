using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Chat;

/// <summary>
/// What members do with threads, which includes the posts of forums. The permissions of the channel count for them.
/// </summary>
internal static class ThreadActions
{
    private const int LongestName = 100;
    private const int ThreadsPerPage = 50;

    public static Reply Start(ServerContext context, StartThreadRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        context.RequireInChannel(
            message.Place.Channel,
            Permission.ThreadsAndPolls,
            PermissionLevels.ThreadsAndPollsCreate);

        // No threads within threads.
        ServerContext.Require(message.Place.Thread == 0, ErrorCode.InvalidRequest);
        if (ThreadStore.FindOf(context.Connection, context.Server, message) is long existing)
        {
            // Two people can have the same idea at the same time. Both get the same thread then.
            return new Reply { CreatedId = (ulong)existing };
        }

        string name = CheckName(request.Name);
        context.CountMessage();
        var thread = new ThreadRow(RandomId.Create(), message.Place.Channel, message.Id, name, context.Account);
        ThreadStore.Add(context.Connection, context.Server, thread);
        context.Announce(EventKind.ThreadChanged, thread.Id);
        context.Announce(EventKind.MessageChanged, message.Id);
        return new Reply { CreatedId = (ulong)thread.Id };
    }

    public static Reply Rename(ServerContext context, RenameThreadRequest request)
    {
        ThreadRow thread = FindReadable(context, request.ThreadId);
        RequireChange(context, thread);
        string name = CheckName(request.Name);
        ThreadStore.Rename(context.Connection, context.Server, thread.Id, name);
        if (thread.Creator != context.Account)
        {
            context.Log(LoggedAction.ThreadRenamed, thread.Creator, name);
        }

        context.Announce(EventKind.ThreadChanged, thread.Id);
        return new Reply();
    }

    /// <summary>
    /// Deletes a thread. That concerns messages of others, so its creator alone cannot do it, except for a post without
    /// answers.
    /// </summary>
    public static Reply Delete(ServerContext context, DeleteThreadRequest request)
    {
        ThreadRow thread = FindReadable(context, request.ThreadId);
        bool isPost = context.Access.IsForum(thread.Channel);
        string reason = isPost
            ? PostActions.CheckDeletion(context, thread, request.Reason)
            : CheckModeration(context, thread, request.Reason);

        ThreadStore.Remove(context.Connection, context.Server, thread.Id);
        MessageRemovals.AddThread(context.Connection, context.Server, thread.Id);
        if (reason != "")
        {
            context.Log(LoggedAction.ThreadDeleted, thread.Creator, thread.Name, reason);
        }

        context.Announce(EventKind.ThreadChanged, thread.Id);
        if (!isPost)
        {
            // The message that the thread was started from stays, and no longer names it.
            context.Announce(EventKind.MessageChanged, thread.Message);
        }

        return new Reply();
    }

    public static Reply List(ServerContext context, ListThreadsRequest request)
    {
        context.RequireReadable((long)request.ChannelId);

        // One more than shown, which tells whether there are more.
        List<Thread> threads = ThreadStore.List(
            context.Connection,
            context.Server,
            (long)request.ChannelId,
            MessageActions.ReadLimit(request.BeforeMessageId),
            ThreadsPerPage + 1);
        var list = new ThreadList
        {
            Threads = { threads.Take(ThreadsPerPage) },
            HasMore = threads.Count > ThreadsPerPage,
        };
        return new Reply { ThreadList = list };
    }

    /// <summary>
    /// Ends the request with an error if the member may not change how a thread is described. Its creator may, and
    /// whoever can delete messages.
    /// </summary>
    public static void RequireChange(ServerContext context, ThreadRow thread)
    {
        bool isOwn = thread.Creator == context.Account;
        context.RequireInChannel(
            thread.Channel,
            isOwn ? Permission.ThreadsAndPolls : Permission.ModerateMessages,
            isOwn ? PermissionLevels.ThreadsAndPollsCreate : PermissionLevels.ModerateMessagesDelete);
    }

    /// <summary>Ends the request with an error if the member may not delete messages or gives no reason.</summary>
    /// <returns>The reason.</returns>
    public static string CheckModeration(ServerContext context, ThreadRow thread, string entered)
    {
        context.RequireInChannel(
            thread.Channel,
            Permission.ModerateMessages,
            PermissionLevels.ModerateMessagesDelete);
        string? reason = EnteredText.TidyReason(entered);
        ServerContext.Require(reason is not null, ErrorCode.InvalidReason);
        return reason!;
    }

    /// <summary>Returns a thread or post, unless the member cannot read it.</summary>
    public static ThreadRow FindReadable(ServerContext context, ulong id)
    {
        ThreadRow? thread = ThreadStore.Find(context.Connection, context.Server, (long)id);
        ServerContext.Require(thread is not null, ErrorCode.NotFound);
        context.RequireReadable(thread!.Channel);
        return thread;
    }

    /// <summary>Returns the name of a thread, or the title of a post, in its tidy form.</summary>
    public static string CheckName(string entered)
    {
        string? name = EnteredText.TidyName(entered, LongestName);
        ServerContext.Require(name is not null, ErrorCode.InvalidText);
        return name!;
    }
}
