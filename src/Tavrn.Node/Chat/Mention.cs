namespace Tavrn.Node.Chat;

/// <summary>Someone who is mentioned in a message.</summary>
/// <param name="Kind">Whether it is a person or several people.</param>
/// <param name="Target">The account, role or group, or 0 for everyone.</param>
internal readonly record struct Mention(MentionKind Kind, long Target);
