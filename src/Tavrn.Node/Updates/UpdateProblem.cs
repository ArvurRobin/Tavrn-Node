using System.Text.Json.Serialization;

namespace Tavrn.Node.Updates;

/// <summary>
/// Why a new version was not found or not installed. The page for Node Admins turns it into a sentence.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpdateProblem>))]
internal enum UpdateProblem
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The address gives no usable answer.</summary>
    [JsonStringEnumMemberName("unreachable")]
    Unreachable,

    /// <summary>Somebody else has signed or changed it, so it might be dangerous.</summary>
    [JsonStringEnumMemberName("wrongSignature")]
    WrongSignature,

    /// <summary>There is no version for this system, or it needs another one in between.</summary>
    [JsonStringEnumMemberName("notSuitable")]
    NotSuitable,

    [JsonStringEnumMemberName("damagedDownload")]
    DamagedDownload,

    /// <summary>The disk is full, or the Node may not write.</summary>
    [JsonStringEnumMemberName("cannotSave")]
    CannotSave,

    /// <summary>Nothing is installed without a fresh backup.</summary>
    [JsonStringEnumMemberName("noBackup")]
    NoBackup,
}
