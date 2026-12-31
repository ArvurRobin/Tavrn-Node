using System.Net;

namespace Tavrn.Node.Mail;

/// <summary>What the Node needs to send emails, except for the password, which never leaves the Node again.</summary>
/// <param name="Host">The mail server of the Node Admin's email provider.</param>
/// <param name="Port">Its port for programs that send emails.</param>
/// <param name="Encryption">How the connection to it is encrypted.</param>
/// <param name="Username">Empty if the mail server needs no login.</param>
/// <param name="Sender">The address from which the emails come.</param>
/// <param name="NodeAddress">
/// Where people reach this Node in a browser, for example "https://example.org". The links in emails begin with it,
/// and the Node cannot find it out by itself.
/// </param>
internal sealed record MailSettings(
    string Host,
    int Port,
    MailEncryption Encryption,
    string Username,
    string Sender,
    string NodeAddress)
{
    private const int LongestUsername = 254;

    /// <summary>Returns the settings without needless characters, or nothing if a part is not allowed.</summary>
    public MailSettings? Tidy()
    {
        string host = Host.Trim();
        string username = Username.Trim();
        string sender = Sender.Trim();

        bool isAllowed = Uri.CheckHostName(host) != UriHostNameType.Unknown
            && Port is > IPEndPoint.MinPort and <= IPEndPoint.MaxPort
            && Enum.IsDefined(Encryption)
            && (Encryption != MailEncryption.None || IsThisMachine(host))
            && username.Length <= LongestUsername
            && !username.Any(char.IsControl)
            && EmailAddress.IsAllowed(sender);

        return isAllowed && TidyNodeAddress(NodeAddress.Trim()) is string nodeAddress
            ? new MailSettings(host, Port, Encryption, username, sender, nodeAddress)
            : null;
    }

    /// <summary>
    /// Tells whether the stored password may be used with these settings too. Otherwise someone could send it to a
    /// server of their own by changing the other settings.
    /// </summary>
    public bool HasSameLoginAs(MailSettings? other)
    {
        return other is not null
            && Host == other.Host
            && Port == other.Port
            && Encryption == other.Encryption
            && Username == other.Username;
    }

    private static bool IsThisMachine(string host)
    {
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out IPAddress? address) && IPAddress.IsLoopback(address));
    }

    private static string? TidyNodeAddress(string address)
    {
        bool isAllowed = Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.UserInfo == ""
            && uri.PathAndQuery == "/"
            && uri.Fragment == "";
        return isAllowed ? uri!.GetLeftPart(UriPartial.Authority) : null;
    }
}
