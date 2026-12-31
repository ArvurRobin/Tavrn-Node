namespace Tavrn.Node.Reset;

/// <summary>Answer to every refused request.</summary>
internal sealed record ResetRefusal(ResetError Error);
