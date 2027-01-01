namespace Tavrn.Node.Exports;

/// <summary>How far a long list has been read.</summary>
/// <param name="Server">The number of the Server of the last entry.</param>
/// <param name="Item">The number of the last entry.</param>
internal sealed record ExportPosition(long Server, long Item);
