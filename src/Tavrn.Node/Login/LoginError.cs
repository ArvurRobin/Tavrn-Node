using System.Text.Json.Serialization;

namespace Tavrn.Node.Login;

/// <summary>Why a request about the login or the own account was refused. The pages turn it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LoginError>))]
internal enum LoginError
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The request came over the internet without HTTPS.</summary>
    [JsonStringEnumMemberName("httpsNeeded")]
    HttpsNeeded,

    /// <summary>The request is not in the expected form.</summary>
    [JsonStringEnumMemberName("invalidRequest")]
    InvalidRequest,

    /// <summary>There is no session, or it has ended.</summary>
    [JsonStringEnumMemberName("notLoggedIn")]
    NotLoggedIn,

    /// <summary>Only Node Admins may do this, or another website tried to use the login of a browser.</summary>
    [JsonStringEnumMemberName("notAllowed")]
    NotAllowed,

    /// <summary>
    /// The username, the password or the code is wrong. Which one is not said, because that would help to guess.
    /// </summary>
    [JsonStringEnumMemberName("wrongLogin")]
    WrongLogin,

    /// <summary>Everything was right, but a Node Admin still has to approve the account.</summary>
    [JsonStringEnumMemberName("waitingForApproval")]
    WaitingForApproval,

    /// <summary>Everything was right, but a Node Admin has suspended the account.</summary>
    [JsonStringEnumMemberName("suspended")]
    Suspended,

    /// <summary>Everything was right, but the account is deleted. Its owner can still restore it.</summary>
    [JsonStringEnumMemberName("accountDeleted")]
    AccountDeleted,

    /// <summary>The next try is only possible after a waiting time.</summary>
    [JsonStringEnumMemberName("tooManyTries")]
    TooManyTries,

    /// <summary>The code that should confirm a change is wrong or was used before.</summary>
    [JsonStringEnumMemberName("wrongCode")]
    WrongCode,

    [JsonStringEnumMemberName("invalidUsername")]
    InvalidUsername,

    [JsonStringEnumMemberName("usernameTaken")]
    UsernameTaken,

    /// <summary>The last change of the username was less than a month ago.</summary>
    [JsonStringEnumMemberName("tooManyUsernames")]
    TooManyUsernames,

    /// <summary>Nobody could run the Node any more without this account.</summary>
    [JsonStringEnumMemberName("lastNodeAdmin")]
    LastNodeAdmin,

    /// <summary>The account owns a Server. It has to be handed over or deleted first.</summary>
    [JsonStringEnumMemberName("ownsServer")]
    OwnsServer,

    [JsonStringEnumMemberName("invalidPassword")]
    InvalidPassword,

    /// <summary>The new authenticator was prepared too long ago.</summary>
    [JsonStringEnumMemberName("authenticatorExpired")]
    AuthenticatorExpired,

    /// <summary>The code of the new authenticator is wrong.</summary>
    [JsonStringEnumMemberName("wrongAuthenticatorCode")]
    WrongAuthenticatorCode,

    [JsonStringEnumMemberName("invalidEmail")]
    InvalidEmail,

    /// <summary>Another account has the email address. Only said to people who can read its emails.</summary>
    [JsonStringEnumMemberName("emailTaken")]
    EmailTaken,

    /// <summary>The code could not be sent to the email address.</summary>
    [JsonStringEnumMemberName("emailNotSent")]
    EmailNotSent,

    /// <summary>The code from the email is wrong or too old.</summary>
    [JsonStringEnumMemberName("wrongEmailCode")]
    WrongEmailCode,

    /// <summary>Other exports are running at the moment.</summary>
    [JsonStringEnumMemberName("tooManyExports")]
    TooManyExports,
}
