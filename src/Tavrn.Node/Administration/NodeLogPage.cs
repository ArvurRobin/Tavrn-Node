namespace Tavrn.Node.Administration;

/// <summary>A page of the log of the Node.</summary>
/// <param name="Entries">The newest come first.</param>
/// <param name="HasMore">Whether there are older ones.</param>
internal sealed record NodeLogPage(IReadOnlyList<NodeLogEntry> Entries, bool HasMore);
