using System.Globalization;
using System.Text.RegularExpressions;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>
/// Finds the mentions in the text of a message, and remembers them so that unread ones can be counted. How they are
/// written is described in message.proto.
/// </summary>
internal static partial class Mentions
{
    // Mentioning many people one by one would be a way around the permission to mention everyone.
    private const int MostPerMessage = 20;

    private const string AddSql = """
        INSERT INTO mentions (message_id, target_kind, target_id, server_number, channel_id, thread_id)
        VALUES ($message, $kind, $target, $server, $channel, $thread)
        """;

    private const string RemoveSql = "DELETE FROM mentions WHERE message_id = $message AND server_number = $server";

    /// <summary>Finds who is mentioned. What does not exist on the Server is a normal part of the text.</summary>
    /// <exception cref="RefusedException">The member may not mention them, or there are too many.</exception>
    public static IReadOnlyCollection<Mention> Find(ServerContext context, long channel, string text)
    {
        if (!text.Contains("<@", StringComparison.Ordinal))
        {
            return [];
        }

        ServerLayout layout = context.Permissions.GetLayout(context.Connection, context.Server);
        var found = new HashSet<Mention>();
        foreach (Match match in Pattern().Matches(text))
        {
            if (Read(match) is Mention mention && Exists(context, layout, mention) && found.Add(mention))
            {
                context.RequireInChannel(
                    channel,
                    Permission.Mentions,
                    mention.Kind == MentionKind.Account
                        ? PermissionLevels.MentionsPeople
                        : PermissionLevels.MentionsEveryone);
                ServerContext.Require(found.Count <= MostPerMessage, ErrorCode.TooMany);
            }
        }

        return found;
    }

    /// <summary>Remembers who is mentioned in a message, instead of those before.</summary>
    public static void Set(
        ServerContext context,
        long message,
        Place place,
        IReadOnlyCollection<Mention> mentions,
        bool isNew)
    {
        if (!isNew)
        {
            context.Connection.Run(RemoveSql, ("$message", message), ("$server", context.Server.Value));
        }

        foreach (Mention mention in mentions)
        {
            context.Connection.Run(
                AddSql,
                ("$message", message),
                ("$kind", (long)mention.Kind),
                ("$target", mention.Target),
                ("$server", context.Server.Value),
                ("$channel", place.Channel),
                ("$thread", place.Thread));
            if (place.Thread != 0 && mention.Kind == MentionKind.Account)
            {
                // Someone who has never opened the thread would otherwise not learn about it.
                var account = new AccountId(mention.Target);
                ReadMarkerStore.Begin(context.Connection, context.Server, account, place, message);
            }
        }
    }

    /// <returns>Nothing if the number is too large for an ID.</returns>
    private static Mention? Read(Match match)
    {
        if (match.Groups["everyone"].Success)
        {
            return new Mention(MentionKind.Everyone, 0);
        }

        MentionKind kind = match.Groups["kind"].Value switch
        {
            "role:" => MentionKind.Role,
            "group:" => MentionKind.Group,
            _ => MentionKind.Account,
        };
        return long.TryParse(match.Groups["id"].ValueSpan, CultureInfo.InvariantCulture, out long id)
            ? new Mention(kind, id)
            : null;
    }

    private static bool Exists(ServerContext context, ServerLayout layout, Mention mention)
    {
        return mention.Kind switch
        {
            MentionKind.Account =>
                MemberStore.IsMember(context.Connection, context.Server, new AccountId(mention.Target)),
            MentionKind.Role => layout.FindRole(mention.Target) is not null,
            MentionKind.Group => layout.FindGroup(mention.Target) is not null,
            _ => true,
        };
    }

    [GeneratedRegex("<@(?:(?<everyone>everyone)|(?<kind>role:|group:)?(?<id>[0-9]{1,19}))>")]
    private static partial Regex Pattern();
}
