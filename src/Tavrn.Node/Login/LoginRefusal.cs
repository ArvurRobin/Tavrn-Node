namespace Tavrn.Node.Login;

/// <summary>Answer to every refused request.</summary>
/// <param name="Error">The reason.</param>
/// <param name="WaitSeconds">How long to wait before the next try, or 0.</param>
/// <param name="Reason">What a Node Admin wrote when suspending the account, or nothing.</param>
/// <param name="RestorableUntil">See <see cref="LoginProblem"/>.</param>
internal sealed record LoginRefusal(LoginError Error, int WaitSeconds, string? Reason, long? RestorableUntil);
