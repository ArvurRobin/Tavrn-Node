using System.Text.Json.Serialization;

namespace Tavrn.Node.SignUp;

/// <summary>How people get an account on the Node.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignUpMode>))]
internal enum SignUpMode
{
    /// <summary>Everyone who can reach the Node can sign up.</summary>
    [JsonStringEnumMemberName("open")]
    Open,

    /// <summary>People need an invitation by a Node Admin.</summary>
    [JsonStringEnumMemberName("inviteOnly")]
    InviteOnly,

    /// <summary>Node Admins create each account under a fixed username, and hand it over with an invitation.</summary>
    [JsonStringEnumMemberName("adminCreated")]
    AdminCreated,
}
