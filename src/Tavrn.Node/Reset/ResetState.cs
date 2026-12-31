namespace Tavrn.Node.Reset;

/// <summary>What the page needs to know before it asks for anything.</summary>
/// <param name="NodeName">The display name of the Node.</param>
/// <param name="Username">Whose login it is. The person may have forgotten the name as well.</param>
/// <param name="IsEncrypted">False shows a notice that others in the same network could read along.</param>
internal sealed record ResetState(string NodeName, string Username, bool IsEncrypted);
