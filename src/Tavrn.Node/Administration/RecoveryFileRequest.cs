namespace Tavrn.Node.Administration;

/// <summary>Asks for a new recovery file, for example because the first one is lost.</summary>
/// <param name="Password">What opens the new file.</param>
/// <param name="Code">The second factor.</param>
internal sealed record RecoveryFileRequest(string Password, string Code);
