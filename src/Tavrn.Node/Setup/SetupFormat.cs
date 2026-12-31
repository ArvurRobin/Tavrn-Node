using System.Text.Json;
using System.Text.Json.Serialization;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Setup;

/// <summary>
/// How the setup page and the Node talk to each other. The code for it is generated while building, which the
/// native program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SetupRefusal))]
[JsonSerializable(typeof(SetupState))]
[JsonSerializable(typeof(CheckCodeRequest))]
[JsonSerializable(typeof(PrepareAuthenticatorRequest))]
[JsonSerializable(typeof(PreparedAuthenticator))]
[JsonSerializable(typeof(ConfirmAuthenticatorRequest))]
[JsonSerializable(typeof(CompleteSetupRequest))]
[JsonSerializable(typeof(CompletedSetup))]
internal sealed partial class SetupFormat : JsonSerializerContext;
