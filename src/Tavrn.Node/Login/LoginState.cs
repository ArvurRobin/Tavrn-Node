namespace Tavrn.Node.Login;

/// <summary>What the login page shows before someone logs in.</summary>
/// <param name="NodeName">The display name of the Node.</param>
/// <param name="IsEncrypted">False shows a notice that others in the same network could read along.</param>
internal sealed record LoginState(string NodeName, bool IsEncrypted);
