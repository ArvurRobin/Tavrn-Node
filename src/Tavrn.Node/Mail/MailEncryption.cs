using System.Text.Json.Serialization;

namespace Tavrn.Node.Mail;

/// <summary>How the connection to the mail server is encrypted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MailEncryption>))]
internal enum MailEncryption
{
    /// <summary>From the first byte on. Usual on port 465.</summary>
    [JsonStringEnumMemberName("tls")]
    Tls,

    /// <summary>Starts readable and must switch to encryption before anything else. Usual on port 587.</summary>
    [JsonStringEnumMemberName("startTls")]
    StartTls,

    /// <summary>Only allowed for a mail server on the same machine, where nobody is on the way.</summary>
    [JsonStringEnumMemberName("none")]
    None,
}
