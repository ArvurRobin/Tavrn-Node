using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Updates;

/// <summary>How the settings of updates are stored. The code for it is generated while building.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(UpdateSettings))]
internal sealed partial class UpdateJson : JsonSerializerContext;
