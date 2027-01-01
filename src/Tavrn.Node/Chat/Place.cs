namespace Tavrn.Node.Chat;

/// <summary>Where a message is.</summary>
/// <param name="Channel">The channel, also for messages in a thread.</param>
/// <param name="Thread">The thread, or 0 for the channel itself.</param>
internal readonly record struct Place(long Channel, long Thread);
