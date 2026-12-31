using System.Text.Json.Serialization;

namespace Tavrn.Node.Mail;

/// <summary>What became of an email. Whether it arrives in the end, only the recipient knows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MailResult>))]
internal enum MailResult
{
    /// <summary>The mail server has accepted it.</summary>
    [JsonStringEnumMemberName("sent")]
    Sent,

    /// <summary>The Node Admin has not entered a mail server.</summary>
    [JsonStringEnumMemberName("notSetUp")]
    NotSetUp,

    /// <summary>The mail server does not answer, or not in the expected way.</summary>
    [JsonStringEnumMemberName("unreachable")]
    Unreachable,

    /// <summary>The connection could not be encrypted, or the certificate of the mail server is not valid.</summary>
    [JsonStringEnumMemberName("notEncrypted")]
    NotEncrypted,

    /// <summary>The mail server does not accept the username and password.</summary>
    [JsonStringEnumMemberName("loginRefused")]
    LoginRefused,

    /// <summary>The mail server does not accept the sender, the recipient or the email itself.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused,
}
