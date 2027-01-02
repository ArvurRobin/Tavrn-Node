using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Exports;

/// <summary>The JSON of the web requests for exports.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ExportServerRequest))]
internal sealed partial class ExportFormat : JsonSerializerContext;
