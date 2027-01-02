using Tavrn.Node.Accounts;

namespace Tavrn.Node.Chat;

/// <summary>A thread, or a post of a forum.</summary>
/// <param name="Id">Random, like the ID of a channel.</param>
/// <param name="Channel">The channel whose permissions count for it.</param>
/// <param name="Message">The message that it was started from, or the first one of a post.</param>
/// <param name="Name">What people see. The title of a post.</param>
/// <param name="Creator">Who has started it.</param>
internal sealed record ThreadRow(long Id, long Channel, long Message, string Name, AccountId Creator);
