using System.Text.Json.Serialization;

namespace Tavrn.Node.Updates;

/// <summary>What the Node does when there is a new version.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpdateMode>))]
internal enum UpdateMode
{
    /// <summary>It tells the Node Admins, who start the installation.</summary>
    [JsonStringEnumMemberName("notify")]
    Notify,

    /// <summary>It installs the version at the chosen hour.</summary>
    [JsonStringEnumMemberName("auto")]
    Auto,

    /// <summary>It never asks for new versions by itself.</summary>
    [JsonStringEnumMemberName("off")]
    Off,
}
