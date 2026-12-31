using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.TestClient;

/// <summary>The form in which the profile is stored.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(Profile))]
internal sealed partial class ProfileFormat : JsonSerializerContext;
