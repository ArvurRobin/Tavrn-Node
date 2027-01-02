namespace Tavrn.Node.Chat;

/// <summary>Which posts of a forum someone wants to see.</summary>
/// <param name="Channel">The forum.</param>
/// <param name="Tags">Only posts that have all of these, each one named once.</param>
/// <param name="IsNewestFirst">Otherwise, those with the newest message come first.</param>
/// <param name="Before">Only posts whose message that decides about the order is before this one.</param>
/// <param name="BeforeIsPinned">Whether that one belongs to a pinned post. Those come first in both orders.</param>
internal sealed record PostQuery(
    long Channel,
    IReadOnlyCollection<ulong> Tags,
    bool IsNewestFirst,
    long Before,
    bool BeforeIsPinned);
