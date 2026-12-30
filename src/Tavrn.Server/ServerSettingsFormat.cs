using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Server;

/// <summary>
/// How settings.json is read and written. The code for it is generated while building, which the native
/// program needs.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    // A misspelled setting is refused instead of silently ignored.
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(ServerSettings))]
internal sealed partial class ServerSettingsFormat : JsonSerializerContext;
