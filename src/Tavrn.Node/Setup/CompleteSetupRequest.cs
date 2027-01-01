using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;

namespace Tavrn.Node.Setup;

/// <summary>
/// Last step: everything together. In between, the Node only keeps the authenticator. Without a name for it, no first
/// Server is created.
/// </summary>
internal sealed record CompleteSetupRequest(
    string SetupCode,
    string NodeName,
    string ServerName,
    string Username,
    string Password,
    string RecoveryPassword,
    LegalInformation Legal,
    SignUpSettings SignUp);
