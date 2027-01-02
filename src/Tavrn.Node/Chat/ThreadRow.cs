using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>A post of a forum, with the thread of its answers.</summary>
/// <param name="Id">Random, like the ID of a channel.</param>
/// <param name="Channel">The forum, whose permissions count for it.</param>
/// <param name="Message">The first message.</param>
/// <param name="Name">Its title.</param>
/// <param name="Creator">Who has written it.</param>
/// <param name="Source">The message of a text channel from which it was created, or nothing.</param>
/// <param name="IsPinned">Whether it stays at the top of the forum.</param>
/// <param name="ClosedBy">Who has closed it.</param>
internal sealed record ThreadRow(
    long Id,
    long Channel,
    long Message,
    string Name,
    AccountId Creator,
    long? Source = null,
    bool IsPinned = false,
    ClosedBy ClosedBy = ClosedBy.Nobody);
