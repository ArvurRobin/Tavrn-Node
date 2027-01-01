using System.Text.Json.Serialization;

namespace Tavrn.Node.Servers;

/// <summary>Who may create Servers on the Node.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ServerCreationMode>))]
internal enum ServerCreationMode
{
    [JsonStringEnumMemberName("nodeAdmins")]
    NodeAdmins,

    /// <summary>Node Admins, and accounts that they have chosen one by one.</summary>
    [JsonStringEnumMemberName("chosenAccounts")]
    ChosenAccounts,

    [JsonStringEnumMemberName("everyone")]
    Everyone,
}
