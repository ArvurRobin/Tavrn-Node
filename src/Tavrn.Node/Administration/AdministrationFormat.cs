using System.Text.Json;
using System.Text.Json.Serialization;
using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;
using Tavrn.Node.Updates;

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
[JsonSerializable(typeof(CancelInviteRequest))]
[JsonSerializable(typeof(AccountRequest))]
[JsonSerializable(typeof(FoundAccounts))]
[JsonSerializable(typeof(SuspendAccountRequest))]
[JsonSerializable(typeof(ConfirmedAccountRequest))]
[JsonSerializable(typeof(CreatedLink))]
[JsonSerializable(typeof(SaveMailRequest))]
[JsonSerializable(typeof(TestMailRequest))]
[JsonSerializable(typeof(TestedMail))]
[JsonSerializable(typeof(ConnectionLimitRequest))]
[JsonSerializable(typeof(InactivityRequest))]
[JsonSerializable(typeof(ServerAdministrationState))]
[JsonSerializable(typeof(FoundServers))]
[JsonSerializable(typeof(ServerActionRequest))]
[JsonSerializable(typeof(NameOwnerRequest))]
[JsonSerializable(typeof(ServerCreationRequest))]
[JsonSerializable(typeof(ServerCreatorRequest))]
[JsonSerializable(typeof(AdministeredSetting))]
[JsonSerializable(typeof(ServerLimitRequest))]
[JsonSerializable(typeof(NodeLogPage))]
[JsonSerializable(typeof(NodeReportList))]
[JsonSerializable(typeof(DecideNodeReportRequest))]
[JsonSerializable(typeof(DecidedReport))]
[JsonSerializable(typeof(BackupState))]
[JsonSerializable(typeof(SaveBackupRequest))]
[JsonSerializable(typeof(RecoveryFileRequest))]
[JsonSerializable(typeof(CreatedRecoveryFile))]
[JsonSerializable(typeof(UpdateState))]
[JsonSerializable(typeof(UpdateSettings))]
[JsonSerializable(typeof(InstallUpdateRequest))]
[JsonSerializable(typeof(SignUpSettings))]
[JsonSerializable(typeof(LegalInformation))]
internal sealed partial class AdministrationFormat : JsonSerializerContext;
