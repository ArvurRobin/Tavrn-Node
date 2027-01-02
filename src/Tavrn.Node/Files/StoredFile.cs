namespace Tavrn.Node.Files;

/// <summary>Content in the folder of the Node.</summary>
/// <param name="Number">How the database refers to it.</param>
/// <param name="Hash">Its SHA-256, which is also its name in the folder.</param>
/// <param name="Size">In bytes.</param>
internal sealed record StoredFile(long Number, byte[] Hash, long Size);
