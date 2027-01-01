namespace Tavrn.Node.Administration;

/// <summary>Installs a new version now.</summary>
/// <param name="Version">The one that the page has shown.</param>
/// <param name="Code">The second factor.</param>
internal sealed record InstallUpdateRequest(string Version, string Code);
