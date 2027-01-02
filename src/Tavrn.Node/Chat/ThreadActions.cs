using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>
/// What members do with the threads of posts. The rest about posts is in <see cref="PostActions"/>. The permissions of
/// the forum count for them.
/// </summary>
internal static class ThreadActions
{
    private const int LongestName = 100;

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
    /// Deletes a post with all answers. They are messages of others, so its author can only do it while there are none.
    /// </summary>
    public static Reply Delete(ServerContext context, DeleteThreadRequest request)
    {
        ThreadRow thread = FindReadable(context, request.ThreadId);
        string reason = PostActions.CheckDeletion(context, thread, request.Reason);
        ThreadStore.Remove(context.Connection, context.Server, thread.Id);
        MessageRemovals.AddThread(context.Connection, context.Server, thread.Id);
        if (reason != "")
        {
            context.Log(LoggedAction.ThreadDeleted, thread.Creator, thread.Name, reason);
        }

        context.Announce(EventKind.ThreadChanged, thread.Id);
        if (thread.Source is long source)
        {
            // It loses its mark.
            context.Announce(EventKind.MessageChanged, source);
        }

        return new Reply();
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
