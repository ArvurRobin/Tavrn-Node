using System.Text.Json.Serialization;

namespace Tavrn.Node.Reset;

/// <summary>Why a step of choosing a new login was refused. The page turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ResetError>))]
internal enum ResetError
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The request came over the internet without HTTPS.</summary>
    [JsonStringEnumMemberName("httpsNeeded")]
    HttpsNeeded,

    /// <summary>The request is not in the expected form.</summary>
    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    /// <summary>The code from the link is wrong, used or expired.</summary>
    [JsonStringEnumMemberName("invalidCode")]
    InvalidCode,

    [JsonStringEnumMemberName("invalidPassword")]
    InvalidPassword,

    /// <summary>The authenticator was prepared too long ago.</summary>
    [JsonStringEnumMemberName("authenticatorExpired")]
    AuthenticatorExpired,

    [JsonStringEnumMemberName("wrongAuthenticatorCode")]
    WrongAuthenticatorCode,
}
