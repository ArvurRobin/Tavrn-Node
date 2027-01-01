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

    [JsonStringEnumMemberName("invalidInactivity")]
    InvalidInactivity,

    [JsonStringEnumMemberName("invalidEmail")]
    InvalidEmail,

    [JsonStringEnumMemberName("invalidMailSettings")]
    InvalidMailSettings,

    /// <summary>The stored password only belongs to the mail server and username that were saved with it.</summary>
    [JsonStringEnumMemberName("mailPasswordNeeded")]
    MailPasswordNeeded,

    /// <summary>Who may create Servers, and how many.</summary>
    [JsonStringEnumMemberName("invalidServerCreation")]
    InvalidServerCreation,

    /// <summary>A default or a limit for Servers.</summary>
    [JsonStringEnumMemberName("invalidServerLimit")]
    InvalidServerLimit,

    /// <summary>The new Owner has to be a member of the Server.</summary>
    [JsonStringEnumMemberName("notAMember")]
    NotAMember,

    /// <summary>The action needs a reason, which must not be too long.</summary>
    [JsonStringEnumMemberName("invalidReason")]
    InvalidReason,

    /// <summary>Node Admins cannot suspend or reset themselves.</summary>
    [JsonStringEnumMemberName("ownAccount")]
    OwnAccount,

    /// <summary>The code that should confirm the change is wrong or was used before.</summary>
    [JsonStringEnumMemberName("wrongCode")]
    WrongCode,

    /// <summary>The next try is only possible after a waiting time.</summary>
    [JsonStringEnumMemberName("tooManyTries")]
    TooManyTries,

    /// <summary>Other exports are running at the moment.</summary>
    [JsonStringEnumMemberName("tooManyExports")]
    TooManyExports,
}
