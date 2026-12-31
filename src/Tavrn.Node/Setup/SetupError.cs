using System.Text.Json.Serialization;

namespace Tavrn.Node.Setup;

/// <summary>Why a step of the setup was refused. The setup page turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SetupError>))]
internal enum SetupError
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The Node already has a Node Admin.</summary>
    [JsonStringEnumMemberName("alreadyDone")]
    AlreadyDone,

    /// <summary>The page was opened over the internet without HTTPS.</summary>
    [JsonStringEnumMemberName("httpsNeeded")]
    HttpsNeeded,

    /// <summary>The request is not what the setup page would send.</summary>
    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    [JsonStringEnumMemberName("wrongSetupCode")]
    WrongSetupCode,

    [JsonStringEnumMemberName("invalidNodeName")]
    InvalidNodeName,

    [JsonStringEnumMemberName("invalidUsername")]
    InvalidUsername,

    [JsonStringEnumMemberName("invalidPassword")]
    InvalidPassword,

    [JsonStringEnumMemberName("invalidRecoveryPassword")]
    InvalidRecoveryPassword,

    [JsonStringEnumMemberName("invalidLegalInformation")]
    InvalidLegalInformation,

    [JsonStringEnumMemberName("wrongAuthenticatorCode")]
    WrongAuthenticatorCode,
}
