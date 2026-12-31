using System.Text.Json.Serialization;

namespace Tavrn.Node.Administration;

/// <summary>Why a request of a Node Admin was refused. The page turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AdministrationError>))]
internal enum AdministrationError
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    /// <summary>The account is not a Node Admin any more.</summary>
    [JsonStringEnumMemberName("notAllowed")]
    NotAllowed,

    /// <summary>The account or invitation is gone, for example because another Node Admin was faster.</summary>
    [JsonStringEnumMemberName("notFound")]
    NotFound,

    [JsonStringEnumMemberName("invalidUsername")]
    InvalidUsername,

    [JsonStringEnumMemberName("usernameTaken")]
    UsernameTaken,

    [JsonStringEnumMemberName("invalidSignUpSettings")]
    InvalidSignUpSettings,

    [JsonStringEnumMemberName("invalidLegalInformation")]
    InvalidLegalInformation,

    /// <summary>Open sign-up needs the complete legal information.</summary>
    [JsonStringEnumMemberName("legalInformationIncomplete")]
    LegalInformationIncomplete,

    [JsonStringEnumMemberName("invalidConnectionLimit")]
    InvalidConnectionLimit,
}
