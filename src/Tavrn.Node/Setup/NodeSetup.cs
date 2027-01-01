using System.Text;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Identity;
using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Setup;

/// <summary>
/// Leads through the first setup: the Node gets its name and its first Node Admin. Afterwards it is closed for good.
/// </summary>
internal sealed class NodeSetup : IDisposable
{
    private readonly SetupInvitation _invitation;
    private readonly IAccounts _accounts;
    private readonly LegalPage _legalPage;
    private readonly SignUpPolicy _signUpPolicy;
    private readonly Database _database;
    private readonly NodeKeys _keys;
    private readonly TimeProvider _time;

    // Lets one request at a time work on the authenticator and finish the setup.
    private readonly SemaphoreSlim _turn = new(1);

    private AuthenticatorSecret? _authenticator;

    // The step of the code that confirmed the authenticator, or nothing while it is not confirmed.
    private long? _confirmedStep;

    private volatile bool _isOpen;

    public NodeSetup(
        SetupInvitation invitation,
        IAccounts accounts,
        LegalPage legalPage,
        SignUpPolicy signUpPolicy,
        Database database,
        NodeKeys keys,
        TimeProvider time)
    {
        _invitation = invitation;
        _accounts = accounts;
        _legalPage = legalPage;
        _signUpPolicy = signUpPolicy;
        _database = database;
        _keys = keys;
        _time = time;
    }

    /// <summary>True until the Node has its first Node Admin.</summary>
    public bool IsOpen => _isOpen;

    /// <summary>Finds out whether the Node still has to be set up. Must run before the first request arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _isOpen = !await _accounts.HasNodeAdminAsync(cancellationToken);
        if (!_isOpen)
        {
            _invitation.Withdraw();
        }
    }

    /// <summary>Tells the person at the machine how to continue. Only while the setup is open.</summary>
    public void Announce(int port)
    {
        _invitation.Announce(port);
    }

    public SetupError CheckCode(string setupCode)
    {
        if (!_isOpen)
        {
            return SetupError.AlreadyDone;
        }

        return _invitation.IsCode(setupCode) ? SetupError.None : SetupError.WrongSetupCode;
    }

    /// <summary>Creates a new authenticator secret, which replaces an earlier one.</summary>
    public async Task<(SetupError Error, PreparedAuthenticator? Prepared)> PrepareAuthenticatorAsync(
        PrepareAuthenticatorRequest request,
        CancellationToken cancellationToken)
    {
        SetupError error = CheckNames(request.SetupCode, request.NodeName, request.Username);
        if (error != SetupError.None)
        {
            return (error, null);
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            _authenticator?.Dispose();
            _authenticator = AuthenticatorSecret.Create();
            _confirmedStep = null;

            string nodeName = NodeName.Tidy(request.NodeName)!;
            return (SetupError.None, PreparedAuthenticator.Create(_authenticator, nodeName, request.Username));
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Checks a code of the prepared authenticator. This is a step of its own, because a code is only valid for
    /// about a minute, and choosing another password can take longer.
    /// </summary>
    public async Task<SetupError> ConfirmAuthenticatorAsync(
        ConfirmAuthenticatorRequest request,
        CancellationToken cancellationToken)
    {
        SetupError error = CheckCode(request.SetupCode);
        if (error != SetupError.None)
        {
            return error;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            DateTimeOffset now = _time.GetUtcNow();
            if (_authenticator?.TryUse(request.AuthenticatorCode, now, lastUsedStep: 0, out long usedStep) != true)
            {
                return SetupError.WrongAuthenticatorCode;
            }

            _confirmedStep = usedStep;
            return SetupError.None;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Creates the first Node Admin and closes the setup.</summary>
    public async Task<(SetupError Error, CompletedSetup? Completed)> CompleteAsync(
        CompleteSetupRequest request,
        CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            SetupError error = Check(request);
            return error == SetupError.None
                ? await CreateNodeAdminAsync(request, cancellationToken)
                : (error, null);
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose()
    {
        _authenticator?.Dispose();
        _turn.Dispose();
    }

    private static SetupError CheckSignUp(LegalInformation? legal, SignUpSettings signUp)
    {
        if (legal is null)
        {
            return SetupError.InvalidLegalInformation;
        }

        if (!signUp.IsAllowed())
        {
            return SetupError.InvalidSignUpSettings;
        }

        return signUp.FitsTo(legal) ? SetupError.None : SetupError.LegalInformationIncomplete;
    }

    private SetupError CheckNames(string setupCode, string nodeName, string username)
    {
        SetupError error = CheckCode(setupCode);
        if (error != SetupError.None)
        {
            return error;
        }

        if (NodeName.Tidy(nodeName) is null)
        {
            return SetupError.InvalidNodeName;
        }

        return Username.IsAllowed(username) ? SetupError.None : SetupError.InvalidUsername;
    }

    private SetupError Check(CompleteSetupRequest request)
    {
        SetupError error = CheckNames(request.SetupCode, request.NodeName, request.Username);
        if (error != SetupError.None)
        {
            return error;
        }

        // The name of a Server follows the same rules as a username.
        if (request.ServerName != "" && !Username.IsAllowed(request.ServerName))
        {
            return SetupError.InvalidServerName;
        }

        if (!PasswordRules.Allows(request.Password))
        {
            return SetupError.InvalidPassword;
        }

        if (!PasswordRules.Allows(request.RecoveryPassword))
        {
            return SetupError.InvalidRecoveryPassword;
        }

        error = CheckSignUp(request.Legal.Tidy(), request.SignUp);
        if (error != SetupError.None)
        {
            return error;
        }

        return _confirmedStep is null ? SetupError.WrongAuthenticatorCode : SetupError.None;
    }

    private async Task<(SetupError Error, CompletedSetup? Completed)> CreateNodeAdminAsync(
        CompleteSetupRequest request,
        CancellationToken cancellationToken)
    {
        // Everything that can fail comes before the account, because the account closes the setup.
        byte[] recoveryFile = _keys.CreateRecoveryFile(request.RecoveryPassword, _time);
        OneTimeCode[] backupCodes = BackupCodes.Create();
        string nodeName = NodeName.Tidy(request.NodeName)!;
        await _database.WriteAsync(
            connection => NodeSettingsTable.Write(connection, NodeSettingsTable.DisplayName, nodeName),
            cancellationToken);
        await _legalPage.SaveAsync(request.Legal.Tidy()!, cancellationToken);
        await _signUpPolicy.SaveAsync(request.SignUp, cancellationToken);

        var account = new NewAccount(
            request.Username,
            request.Password,
            _authenticator!,
            _confirmedStep!.Value,
            backupCodes);

        string? serverName = request.ServerName == "" ? null : request.ServerName;
        if (!await _accounts.TryCreateFirstNodeAdminAsync(account, serverName, cancellationToken))
        {
            return (SetupError.AlreadyDone, null);
        }

        _isOpen = false;
        _invitation.Withdraw();
        _authenticator!.Dispose();
        _authenticator = null;

        string recoveryFileText = Encoding.UTF8.GetString(recoveryFile);
        return (SetupError.None, new CompletedSetup(BackupCodes.Reveal(backupCodes), recoveryFileText));
    }
}
