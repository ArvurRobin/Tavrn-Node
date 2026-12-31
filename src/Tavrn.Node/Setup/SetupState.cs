namespace Tavrn.Node.Setup;

/// <summary>What the setup page needs to know before it asks for anything.</summary>
/// <param name="IsEncrypted">False shows a notice that others in the same network could read along.</param>
internal sealed record SetupState(bool IsEncrypted);
