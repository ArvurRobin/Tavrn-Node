using Tavrn.Node.Accounts;

namespace Tavrn.Node.Chat;

/// <summary>A message that is about to be saved.</summary>
/// <param name="Place">Where it goes.</param>
/// <param name="Author">Who sends it.</param>
/// <param name="Text">Already checked.</param>
/// <param name="ReplyTo">The message that it replies to, or nothing.</param>
/// <param name="SentAt">In milliseconds since 1970, UTC.</param>
internal sealed record NewMessage(Place Place, AccountId Author, string Text, long? ReplyTo, long SentAt);
