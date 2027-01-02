using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Files;

/// <summary>A file that is on its way, or that no message uses yet.</summary>
/// <param name="Id">Becomes the ID of the file or item.</param>
/// <param name="Channel">The channel of the message that it is for, or nothing.</param>
/// <param name="ItemKind">What it will be in the repository. Unspecified for a message or a thumbnail.</param>
/// <param name="Name">As the person has called it.</param>
/// <param name="Size">In bytes.</param>
/// <param name="FileNumber">Where the content is, or nothing until everything has arrived.</param>
/// <param name="Facts">What it is. Only known once everything has arrived.</param>
internal sealed record UploadRow(
    long Id,
    long? Channel,
    ItemKind ItemKind,
    string Name,
    long Size,
    long? FileNumber,
    FileFacts Facts)
{
    /// <summary>Whether it is going to be the thumbnail of a channel.</summary>
    public bool IsForThumbnail => Channel is null && ItemKind == ItemKind.Unspecified;
}
