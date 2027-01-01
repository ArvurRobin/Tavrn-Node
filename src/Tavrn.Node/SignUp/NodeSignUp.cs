using System.Net;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Legal;
using Tavrn.Node.Storage;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.SignUp;

/// <summary>
/// Leads people to an account on the Node, with an invitation or, if the Node Admin allows it, without one.
/// </summary>
internal sealed class NodeSignUp
{
    // Families and offices share one address, so a few people can sign up at once. Invited people do not count.
    private const int MostAccountsPerAddress = 5;

    // Also limits how fast someone can find out which usernames exist.
    private const int MostPreparationsPerAddress = 30;

    private static readonly TimeSpan s_period = TimeSpan.FromHours(1);

    private readonly SignUpPolicy _policy;
    private readonly IAccounts _accounts;
    private readonly LegalPage _legalPage;
    private readonly Database _database;
    private readonly AuthenticatorTicket _ticket;
    private readonly TimeProvider _time;
    private readonly AddressLimit _accountLimit;
    private readonly AddressLimit _preparationLimit;

    public NodeSignUp(
        SignUpPolicy policy,
        IAccounts accounts,
        LegalPage legalPage,
        Database database,
        AuthenticatorTicket ticket,
        TimeProvider time)
    {
        _policy = policy;
        _accounts = accounts;
        _legalPage = legalPage;
        _database = database;
        _ticket = ticket;
        _time = time;
        _accountLimit = new AddressLimit(MostAccountsPerAddress, s_period, time);
        _preparationLimit = new AddressLimit(MostPreparationsPerAddress, s_period, time);
    }

    /// <summary>Tells whether and how this person can sign up.</summary>
    /// <param name="request">What the page has sent.</param>
    /// <param name="isEncrypted">Whether the page was loaded with HTTPS.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task<(SignUpError Error, SignUpState? State)> StartAsync(
        StartSignUpRequest request,
        bool isEncrypted,
        CancellationToken cancellationToken)
    {
        SignUpAccess access = await CheckAccessAsync(request.InviteCode, cancellationToken);
        if (access.Error != SignUpError.None)
        {
            return (access.Error, null);
        }

        SignUpSettings settings = _policy.Current;
        var state = new SignUpState(
            await ReadNodeNameAsync(cancellationToken),
            access.Invite?.Username,
            settings.MinimumAge,
            HasRules(),
            NeedsApproval(access, settings),
            access.Server,
            isEncrypted);
        return (SignUpError.None, state);
    }

    /// <summary>Checks the username and creates an authenticator secret.</summary>
    public async Task<(SignUpError Error, PreparedSignUp? Prepared)> PrepareAsync(
        PrepareSignUpRequest request,
        IPAddress address,
        CancellationToken cancellationToken)
    {
        SignUpAccess access = await CheckAccessAsync(request.InviteCode, cancellationToken);
        if (access.Error != SignUpError.None)
        {
            return (access.Error, null);
        }

        if (!access.IsInvited && !_preparationLimit.TryCount(address))
        {
            return (SignUpError.TooManyTries, null);
        }

        string username = access.Invite?.Username ?? request.Username;
        if (!Username.IsAllowed(username))
        {
            return (SignUpError.InvalidUsername, null);
        }

        // A name from the invitation is kept for this person, so it never counts as free.
        if (access.Invite?.Username is null && !await _accounts.IsUsernameFreeAsync(username, cancellationToken))
        {
            return (SignUpError.UsernameTaken, null);
        }

        using var authenticator = AuthenticatorSecret.Create();
        string nodeName = await ReadNodeNameAsync(cancellationToken);
        var prepared = PreparedAuthenticator.Create(authenticator, nodeName, username);
        return (SignUpError.None, new PreparedSignUp(prepared, _ticket.Write(authenticator)));
    }

    /// <summary>Creates the account.</summary>
    public async Task<(SignUpError Error, CompletedSignUp? Completed)> CompleteAsync(
        CompleteSignUpRequest request,
        IPAddress address,
        CancellationToken cancellationToken)
    {
        SignUpAccess access = await CheckAccessAsync(request.InviteCode, cancellationToken);
        if (access.Error != SignUpError.None)
        {
            return (access.Error, null);
        }

        string username = access.Invite?.Username ?? request.Username;
        SignUpError error = CheckEntries(request, access, username);
        if (error != SignUpError.None)
        {
            return (error, null);
        }

        if (!_ticket.TryRead(request.Ticket, out AuthenticatorSecret? authenticator))
        {
            return (SignUpError.AuthenticatorExpired, null);
        }

        using (authenticator)
        {
            if (!authenticator.TryUse(request.AuthenticatorCode, _time.GetUtcNow(), lastUsedStep: 0, out long usedStep))
            {
                return (SignUpError.WrongAuthenticatorCode, null);
            }

            // Counted last, so that typing mistakes cost nothing, but before the password, whose protection is slow.
            if (!access.IsInvited && !_accountLimit.TryCount(address))
            {
                return (SignUpError.TooManyTries, null);
            }

            var account = new NewAccount(username, request.Password, authenticator, usedStep, BackupCodes.Create());
            return await CreateAsync(account, access, cancellationToken);
        }
    }

    private static bool NeedsApproval(SignUpAccess access, SignUpSettings settings)
    {
        return !access.IsInvited && settings.NeedsApproval;
    }

    private static SignUpError ToError(SignUpResult result)
    {
        return result switch
        {
            SignUpResult.Created => SignUpError.None,
            SignUpResult.UsernameTaken => SignUpError.UsernameTaken,
            _ => SignUpError.InvalidInvite,
        };
    }

    private async Task<(SignUpError Error, CompletedSignUp? Completed)> CreateAsync(
        NewAccount account,
        SignUpAccess access,
        CancellationToken cancellationToken)
    {
        bool isWaiting = NeedsApproval(access, _policy.Current);
        SignUpResult result = access switch
        {
            { Invite: not null } => await _accounts.SignUpWithInviteAsync(account, access.Code!, cancellationToken),
            { IsInvited: true } =>
                await _accounts.SignUpWithServerInviteAsync(account, access.Code!, cancellationToken),
            _ => await _accounts.SignUpAsync(account, isWaiting, cancellationToken),
        };

        return result == SignUpResult.Created
            ? (SignUpError.None, new CompletedSignUp(BackupCodes.Reveal(account.BackupCodes), isWaiting))
            : (ToError(result), null);
    }

    private async Task<SignUpAccess> CheckAccessAsync(string inviteCode, CancellationToken cancellationToken)
    {
        SignUpSettings settings = _policy.Current;
        bool isOpen = settings.Mode == SignUpMode.Open && settings.FitsTo(_legalPage.Information);
        if (inviteCode == "")
        {
            return new SignUpAccess(isOpen ? SignUpError.None : SignUpError.InviteNeeded);
        }

        if (!OneTimeCode.TryRead(inviteCode, out OneTimeCode? code))
        {
            return new SignUpAccess(SignUpError.InvalidInvite);
        }

        NodeInvite? invite = await _accounts.FindInviteAsync(code, cancellationToken);
        if (invite is null)
        {
            return await CheckServerInviteAsync(code, settings, isOpen, cancellationToken);
        }

        // Invitations without a username may be left from the time before the Node Admin changed the mode.
        bool isValid = invite.Username is not null || settings.Mode != SignUpMode.AdminCreated;
        return isValid
            ? new SignUpAccess(SignUpError.None, code, invite)
            : new SignUpAccess(SignUpError.InvalidInvite);
    }

    /// <summary>Invitations to a Server have a code of the same form.</summary>
    private async Task<SignUpAccess> CheckServerInviteAsync(
        OneTimeCode code,
        SignUpSettings settings,
        bool isOpen,
        CancellationToken cancellationToken)
    {
        bool createsAccount = settings.AllowsServerInvites && settings.Mode != SignUpMode.AdminCreated;
        ServerPreview? server = createsAccount || isOpen
            ? await _accounts.FindServerInviteAsync(code, cancellationToken)
            : null;
        return server is null
            ? new SignUpAccess(SignUpError.InvalidInvite)
            : new SignUpAccess(
                SignUpError.None,
                code,
                Server: new InvitingServer(server.Server.Server.DisplayName, server.Rules, createsAccount));
    }

    private SignUpError CheckEntries(CompleteSignUpRequest request, SignUpAccess access, string username)
    {
        if (!Username.IsAllowed(username))
        {
            return SignUpError.InvalidUsername;
        }

        if (!PasswordRules.Allows(request.Password))
        {
            return SignUpError.InvalidPassword;
        }

        if (!request.ConfirmsAge)
        {
            return SignUpError.AgeNotConfirmed;
        }

        bool mustAcceptServerRules = access.Server is { IsJoined: true, Rules: not "" };
        bool hasAccepted = (request.AcceptsRules || !HasRules())
            && (request.AcceptsServerRules || !mustAcceptServerRules);
        return hasAccepted ? SignUpError.None : SignUpError.RulesNotAccepted;
    }

    private bool HasRules()
    {
        return _legalPage.Information.Rules != "";
    }

    private async Task<string> ReadNodeNameAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(NodeSettingsTable.ReadDisplayName, cancellationToken);
    }
}
