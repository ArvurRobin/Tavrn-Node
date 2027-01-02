using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Files;

/// <summary>The JSON of the web requests for files.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FileRefusal))]
internal sealed partial class FileFormat : JsonSerializerContext;
