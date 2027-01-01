using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tavrn.Node.Login;

/// <summary>
/// How apps and pages talk to the Node about the login and the own account. The code for it is generated while
/// building, which the native program needs.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    // A request with a missing or empty part is refused while reading.
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(LoginRefusal))]
[JsonSerializable(typeof(LoginState))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(CompletedLogin))]
[JsonSerializable(typeof(AccountState))]
[JsonSerializable(typeof(EndSessionsRequest))]
[JsonSerializable(typeof(ChangeUsernameRequest))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(NewBackupCodesRequest))]
[JsonSerializable(typeof(NewBackupCodes))]
[JsonSerializable(typeof(NewAuthenticator))]
[JsonSerializable(typeof(ChangeAuthenticatorRequest))]
[JsonSerializable(typeof(AddEmailRequest))]
[JsonSerializable(typeof(PreparedEmail))]
[JsonSerializable(typeof(ConfirmEmailRequest))]
[JsonSerializable(typeof(RemoveEmailRequest))]
[JsonSerializable(typeof(DeleteAccountRequest))]
[JsonSerializable(typeof(ExportAccountRequest))]
internal sealed partial class LoginFormat : JsonSerializerContext;
