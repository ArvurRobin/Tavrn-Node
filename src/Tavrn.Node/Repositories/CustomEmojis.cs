using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Repositories;

/// <summary>Custom emojis in texts and reactions. How they are written is described in repository.proto.</summary>
internal static class CustomEmojis
{
    private const int MostPerMessage = 20;

    /// <summary>
    /// Notes the use of all custom emojis in a text. What does not exist is a normal part of the text.
    /// </summary>
    /// <exception cref="RefusedException">The member may not use them here, or there are too many.</exception>
    public static void UseAll(ServerContext context, long channel, string text)
    {
        int count = 0;
        foreach (EmojiReference reference in EmojiReference.FindAll(text).Distinct())
        {
            if (Find(context, reference) is RepositoryItem emoji)
            {
                context.RequireInChannel(channel, Permission.Expressions, PermissionLevels.ExpressionsUse);
                ServerContext.Require(++count <= MostPerMessage, ErrorCode.TooMany);
                ItemActions.NoteUse(context, emoji);
            }
        }
    }

    /// <summary>Notes the use of a custom emoji as a reaction.</summary>
    /// <returns>False if the text is not exactly one custom emoji that the member can use here.</returns>
    public static bool TryUse(ServerContext context, string text)
    {
        if (!EmojiReference.TryParse(text, out EmojiReference? reference)
            || Find(context, reference) is not RepositoryItem emoji)
        {
            return false;
        }

        ItemActions.NoteUse(context, emoji);
        return true;
    }

    /// <summary>The name has to be right as well, because others read it where the picture is missing.</summary>
    private static RepositoryItem? Find(ServerContext context, EmojiReference reference)
    {
        RepositoryItem? item = ItemActions.FindForUse(context, reference.ItemId);
        return item is { Kind: ItemKind.Emoji } && item.Name == reference.Name ? item : null;
    }
}
