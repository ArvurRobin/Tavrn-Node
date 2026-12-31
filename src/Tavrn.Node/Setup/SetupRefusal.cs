namespace Tavrn.Node.Setup;

/// <summary>Answer to every refused request.</summary>
internal sealed record SetupRefusal(SetupError Error);
