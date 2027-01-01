using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>Remembers for each member what is read and what is new.</summary>
internal static class ReadMarkerActions
{
    public static Reply MarkRead(ServerContext context, MarkReadRequest request)
    {
        Place place = request.ChannelId == 0 && request.ThreadId == 0
            ? default
            : MessageActions.FindPlace(context, request.ChannelId, request.ThreadId);

        // Otherwise, messages that do not exist yet could already be marked as read.
        ServerContext.Require(
            MessageStore.Exists(context.Connection, context.Server, place, (long)request.MessageId),
            ErrorCode.NotFound);
        ReadMarkerStore.Set(
            context.Connection,
            context.Server,
            context.Account,
            place,
            (long)request.MessageId);
        return new Reply();
    }

    public static Reply LoadUnread(ServerContext context)
    {
        List<Unread> places = ReadMarkerStore.ListUnread(context.Connection, context.Server, context.Account);
        places.RemoveAll(place => !context.Access.CanRead((long)place.ChannelId));
        foreach (Unread place in places)
        {
            place.Mentions = ReadMarkerStore.CountMentions(
                context.Connection,
                context.Server,
                context.Access,
                place);
        }

        return new Reply { UnreadList = new UnreadList { Places = { places } } };
    }
}
