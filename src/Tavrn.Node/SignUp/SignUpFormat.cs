using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.SignUp;

/// <summary>
/// How the sign-up page and the Node talk to each other. The code for it is generated while building, which the
/// native program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SignUpRefusal))]
[JsonSerializable(typeof(StartSignUpRequest))]
[JsonSerializable(typeof(SignUpState))]
[JsonSerializable(typeof(PrepareSignUpRequest))]
[JsonSerializable(typeof(PreparedSignUp))]
[JsonSerializable(typeof(CompleteSignUpRequest))]
[JsonSerializable(typeof(CompletedSignUp))]
internal sealed partial class SignUpFormat : JsonSerializerContext;
