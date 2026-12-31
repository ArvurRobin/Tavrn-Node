using System.Text.Json;
using System.Text.Json.Serialization;
using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;

namespace Tavrn.Node.Administration;

/// <summary>
/// How the page for Node Admins and the Node talk to each other. The code for it is generated while building, which
/// the native program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(AdministrationRefusal))]
[JsonSerializable(typeof(AdministrationState))]
[JsonSerializable(typeof(CreateInviteRequest))]
[JsonSerializable(typeof(CreatedInvite))]
[JsonSerializable(typeof(CancelInviteRequest))]
[JsonSerializable(typeof(WaitingAccountRequest))]
[JsonSerializable(typeof(ConnectionLimitRequest))]
[JsonSerializable(typeof(SignUpSettings))]
[JsonSerializable(typeof(LegalInformation))]
internal sealed partial class AdministrationFormat : JsonSerializerContext;
