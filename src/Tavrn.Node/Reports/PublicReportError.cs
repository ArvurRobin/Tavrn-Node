using System.Text.Json.Serialization;

namespace Tavrn.Node.Reports;

/// <summary>Why the public form was refused. The page turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PublicReportError>))]
internal enum PublicReportError
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    [JsonStringEnumMemberName("httpsNeeded")]
    HttpsNeeded,

    /// <summary>Only people with an account can see something on this Node, and they report it in the app.</summary>
    [JsonStringEnumMemberName("notPublic")]
    NotPublic,

    [JsonStringEnumMemberName("invalidReport")]
    InvalidReport,

    [JsonStringEnumMemberName("invalidEmail")]
    InvalidEmail,

    /// <summary>Too many reports from the same address, or too many that nobody has decided yet.</summary>
    [JsonStringEnumMemberName("tooManyReports")]
    TooManyReports,
}
