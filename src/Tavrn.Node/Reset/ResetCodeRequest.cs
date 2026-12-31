namespace Tavrn.Node.Reset;

/// <summary>First and second step: asks whose login it is, and for an authenticator secret.</summary>
/// <param name="ResetCode">From the link.</param>
internal sealed record ResetCodeRequest(string ResetCode);
