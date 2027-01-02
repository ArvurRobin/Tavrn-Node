namespace Tavrn.Node.Files;

/// <summary>A file of a message or a thumbnail, and its channel, because that decides who may have it.</summary>
/// <param name="Channel">The channel that it belongs to.</param>
/// <param name="Content">The file itself.</param>
internal sealed record FoundAttachment(long Channel, FileContent Content);
