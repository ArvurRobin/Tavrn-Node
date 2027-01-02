namespace Tavrn.Node.Files;

/// <summary>A file of a message, and where the message is, because that decides who may have it.</summary>
/// <param name="Channel">The channel of the message.</param>
/// <param name="Content">The file itself.</param>
internal sealed record FoundAttachment(long Channel, FileContent Content);
