using System.Globalization;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>Searches the messages of one Server, in the channels that the member can read.</summary>
internal static class SearchActions
{
    private const int ResultsPerPage = 25;

    public static Reply Search(ServerContext context, SearchMessagesRequest request)
    {
        long channel = (long)request.ChannelId;
        if (channel != 0)
        {
            context.RequireReadable(channel);
        }

        string? words = SearchWords.CreateQuery(request.Words, context.Server, channel);
        ServerContext.Require(words is not null, ErrorCode.InvalidText);
        var query = new SearchQuery(
            words!,
            ListReadable(context),
            (long)request.AuthorId,
            MessageActions.ReadLimit(request.BeforeMessageId));
        MessagePage page = MessageReader.Search(
            context.Connection,
            context.Server,
            context.Account,
            query,
            ResultsPerPage);
        return new Reply { MessagePage = page };
    }

    /// <summary>Returns a JSON list of numbers, because SQLite takes no lists as values.</summary>
    private static string ListReadable(ServerContext context)
    {
        IEnumerable<string> channels = context.Access.Profile.Channels.ToArray()
            .Where(context.Access.CanRead)
            .Select(channel => channel.ToString(CultureInfo.InvariantCulture));
        return $"[{string.Join(',', channels)}]";
    }
}
