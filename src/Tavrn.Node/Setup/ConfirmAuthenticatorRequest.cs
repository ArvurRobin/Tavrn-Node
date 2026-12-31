namespace Tavrn.Node.Setup;

/// <summary>Third step: shows that the authenticator app was set up correctly.</summary>
internal sealed record ConfirmAuthenticatorRequest(string SetupCode, string AuthenticatorCode);
