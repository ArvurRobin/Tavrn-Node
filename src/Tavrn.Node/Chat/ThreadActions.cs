using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Thread = Tavrn.Protocol.Messages.Thread;

namespace Tavrn.Node.Chat;

/// <summary>What members do with threads. The permissions of the channel count for them.</summary>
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
        bool isOwn = thread.Creator == context.Account;
        context.RequireInChannel(
            thread.Channel,
            isOwn ? Permission.ThreadsAndPolls : Permission.ModerateMessages,
            isOwn ? PermissionLevels.ThreadsAndPollsCreate : PermissionLevels.ModerateMessagesDelete);
        string name = CheckName(request.Name);
        ThreadStore.Rename(context.Connection, context.Server, thread.Id, name);
        if (!isOwn)
        {
            context.Log(LoggedAction.ThreadRenamed, thread.Creator, name);
        }

        context.Announce(EventKind.ThreadChanged, thread.Id);
        return new Reply();
    }

    /// <summary>Deletes a thread. That concerns messages of others, so its creator alone cannot do it.</summary>
    public static Reply Delete(ServerContext context, DeleteThreadRequest request)
    {
        ThreadRow thread = FindReadable(context, request.ThreadId);
        context.RequireInChannel(
            thread.Channel,
            Permission.ModerateMessages,
            PermissionLevels.ModerateMessagesDelete);
        string? reason = EnteredText.TidyReason(request.Reason);
        ServerContext.Require(reason is not null, ErrorCode.InvalidReason);

        ThreadStore.Remove(context.Connection, context.Server, thread.Id);
        MessageRemovals.AddThread(context.Connection, context.Server, thread.Id);
        context.Log(LoggedAction.ThreadDeleted, thread.Creator, thread.Name, reason!);
        context.Announce(EventKind.ThreadChanged, thread.Id);
        context.Announce(EventKind.MessageChanged, thread.Message);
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

    private static ThreadRow FindReadable(ServerContext context, ulong id)
    {
        ThreadRow? thread = ThreadStore.Find(context.Connection, context.Server, (long)id);
        ServerContext.Require(thread is not null, ErrorCode.NotFound);
        context.RequireReadable(thread!.Channel);
        return thread;
    }

    private static string CheckName(string entered)
    {
        string? name = EnteredText.TidyName(entered, LongestName);
        ServerContext.Require(name is not null, ErrorCode.InvalidText);
        return name!;
    }
}
