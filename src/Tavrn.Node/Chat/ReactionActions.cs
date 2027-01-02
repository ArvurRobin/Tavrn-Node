using Tavrn.Node.Events;
using Tavrn.Node.Repositories;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>What members do with reactions.</summary>
internal static class ReactionActions
{
    private const int MostEmojis = 20;
    private const int MostAccountsListed = 200;

    public static Reply React(ServerContext context, ReactRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        context.RequireInChannel(
            message.Place.Channel,
            Permission.Expressions,
            PermissionLevels.ExpressionsUse);

        // Taking back is always possible, because a custom emoji can be gone by now.
        ServerContext.Require(
            !request.IsSet || Emoji.IsAllowed(request.Emoji) || CustomEmojis.TryUse(context, request.Emoji),
            ErrorCode.InvalidText);
        ServerContext.Require(
            !request.IsSet
                || ReactionStore.CountOtherEmojis(context.Connection, context.Server, message.Id, request.Emoji)
                    < MostEmojis,
            ErrorCode.TooMany);

        bool hasChanged = request.IsSet
            ? ReactionStore.Add(context.Connection, context.Server, message.Id, context.Account, request.Emoji)
            : ReactionStore.Remove(context.Connection, context.Server, message.Id, context.Account, request.Emoji);
        if (hasChanged)
        {
            AnnounceMarks(context, message.Id);
        }

        return new Reply();
    }

    public static Reply List(ServerContext context, ListReactionsRequest request)
    {
        MessageRow message = MessageActions.FindReadable(context, request.MessageId);
        List<ulong> accounts = ReactionStore.ListAccounts(
            context.Connection,
            context.Server,
            message.Id,
            request.Emoji,
            MostAccountsListed);
        return new Reply { AccountList = new AccountList { AccountIds = { accounts } } };
    }

    /// <summary>Tells everyone the new numbers, and the other devices of the member what the member has done.</summary>
    public static void AnnounceMarks(ServerContext context, long message)
    {
        context.Announce(EventKind.MessageChanged, message);
        EventLog.AddForMember(
            context.Connection,
            EventKind.OwnMarksChanged,
            context.Server,
            context.Account,
            message);
    }
}
