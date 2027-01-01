namespace Tavrn.Node.Administration;

/// <summary>A page of Servers.</summary>
/// <param name="Servers">In the order of their names.</param>
/// <param name="HasMore">Whether the word fits to more Servers than these.</param>
internal sealed record FoundServers(IReadOnlyList<ServerSummary> Servers, bool HasMore);
