namespace Tavrn.Node.Setup;

/// <summary>Second step: the names, for which the Node then prepares an authenticator.</summary>
internal sealed record PrepareAuthenticatorRequest(string SetupCode, string NodeName, string Username);
