using Tavrn.Hosting.Security;
using QrCodeDrawer = Net.Codecrete.QrCodeGenerator.QrCode;

namespace Tavrn.Node.Accounts;

/// <summary>What the person adds to an authenticator app.</summary>
/// <param name="Secret">For typing it in by hand.</param>
/// <param name="QrCode">The same for scanning, as an SVG image.</param>
internal sealed record PreparedAuthenticator(string Secret, string QrCode)
{
    // The QR code needs an empty border, or cameras do not find it.
    private const int QrCodeBorder = 4;

    /// <param name="authenticator">Stays with the caller, who wipes it.</param>
    /// <param name="nodeName">Shown in the app, next to the username.</param>
    /// <param name="username">The name of the account.</param>
    public static PreparedAuthenticator Create(AuthenticatorSecret authenticator, string nodeName, string username)
    {
        string address = authenticator.RevealAsAddress(nodeName, username);
        string qrCode = QrCodeDrawer.EncodeText(address, QrCodeDrawer.Ecc.Medium).ToSvgString(QrCodeBorder);
        return new PreparedAuthenticator(authenticator.Reveal(), qrCode);
    }
}
