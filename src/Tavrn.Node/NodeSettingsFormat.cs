using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node;

/// <summary>
/// How settings.json is read and written. The code for it is generated while building, which the native
/// program needs.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    // A misspelled setting is refused instead of silently ignored.
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    // "null" for a list is refused as well.
    RespectNullableAnnotations = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(NodeSettings))]
internal sealed partial class NodeSettingsFormat : JsonSerializerContext;
