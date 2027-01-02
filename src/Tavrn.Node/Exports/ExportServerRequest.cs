namespace Tavrn.Node.Exports;

/// <summary>Asks for everything on a Server.</summary>
/// <param name="Code">From the authenticator app, or a backup code.</param>
internal sealed record ExportServerRequest(string Code);
