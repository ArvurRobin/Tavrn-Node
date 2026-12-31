namespace Tavrn.Node.Setup;

/// <summary>What the person adds to an authenticator app.</summary>
/// <param name="Secret">For typing it in by hand.</param>
/// <param name="QrCode">The same for scanning, as an SVG image.</param>
internal sealed record PreparedAuthenticator(string Secret, string QrCode);
