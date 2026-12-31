namespace Tavrn.Node.Login;

/// <summary>The device is logged in.</summary>
/// <param name="SessionKey">Only for apps. A browser gets it as a cookie instead.</param>
internal sealed record CompletedLogin(string? SessionKey);
