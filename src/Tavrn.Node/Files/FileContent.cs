namespace Tavrn.Node.Files;

/// <summary>A file that someone may download.</summary>
/// <param name="Id">The ID of the file or item. Its content never changes.</param>
/// <param name="Name">What the file is called when it is saved.</param>
/// <param name="Hash">Where the content is, see <see cref="ContentFolder"/>.</param>
/// <param name="Type">Decides whether a browser may show it.</param>
internal sealed record FileContent(long Id, string Name, byte[] Hash, MediaType Type);
