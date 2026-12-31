using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Reset;

/// <summary>
/// How the page for a new login and the Node talk to each other. The code for it is generated while building, which
/// the native program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ResetRefusal))]
[JsonSerializable(typeof(ResetCodeRequest))]
[JsonSerializable(typeof(ResetState))]
[JsonSerializable(typeof(PreparedLogin))]
[JsonSerializable(typeof(CompleteResetRequest))]
[JsonSerializable(typeof(CompletedReset))]
internal sealed partial class ResetFormat : JsonSerializerContext;
