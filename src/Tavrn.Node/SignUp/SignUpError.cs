using System.Text.Json.Serialization;

namespace Tavrn.Node.SignUp;

/// <summary>Why a step of the sign-up was refused. The sign-up page turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignUpError>))]
internal enum SignUpError
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The page was opened over the internet without HTTPS.</summary>
    [JsonStringEnumMemberName("httpsNeeded")]
    HttpsNeeded,

    /// <summary>The request is not what the sign-up page would send.</summary>
    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    /// <summary>The Node does not have open sign-up.</summary>
    [JsonStringEnumMemberName("inviteNeeded")]
    InviteNeeded,

    /// <summary>The invitation is wrong, used or expired.</summary>
    [JsonStringEnumMemberName("invalidInvite")]
    InvalidInvite,

    [JsonStringEnumMemberName("invalidUsername")]
    InvalidUsername,

    [JsonStringEnumMemberName("usernameTaken")]
    UsernameTaken,

    [JsonStringEnumMemberName("invalidPassword")]
    InvalidPassword,

    [JsonStringEnumMemberName("ageNotConfirmed")]
    AgeNotConfirmed,

    [JsonStringEnumMemberName("rulesNotAccepted")]
    RulesNotAccepted,

    /// <summary>The authenticator was prepared too long ago, or before the Node got other keys.</summary>
    [JsonStringEnumMemberName("authenticatorExpired")]
    AuthenticatorExpired,

    [JsonStringEnumMemberName("wrongAuthenticatorCode")]
    WrongAuthenticatorCode,

    /// <summary>Too many people signed up from the same address within a short time.</summary>
    [JsonStringEnumMemberName("tooManyTries")]
    TooManyTries,
}
