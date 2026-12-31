namespace Tavrn.Node.Login;

/// <summary>Answer to every refused request.</summary>
/// <param name="Error">The reason.</param>
/// <param name="WaitSeconds">How long to wait before the next try, or 0.</param>
internal sealed record LoginRefusal(LoginError Error, int WaitSeconds);
