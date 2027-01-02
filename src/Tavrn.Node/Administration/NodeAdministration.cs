using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Files;
using Tavrn.Node.Legal;
using Tavrn.Node.Mail;
using Tavrn.Node.SignUp;
using Tavrn.Node.Web;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>The settings of the whole Node that Node Admins change after the setup.</summary>
internal sealed class NodeAdministration
{
    private readonly AccountAdministration _accounts;
    private readonly SignUpPolicy _signUp;
    private readonly LegalPage _legalPage;
    private readonly NodeMail _mail;
    private readonly ConnectionRule _connections;
    private readonly InactiveAccounts _inactiveAccounts;
    private readonly ContentFolder _files;
    private readonly TimeProvider _time;

    public NodeAdministration(
        AccountAdministration accounts,
        SignUpPolicy signUp,
        LegalPage legalPage,
        NodeMail mail,
        ConnectionRule connections,
        InactiveAccounts inactiveAccounts,
        ContentFolder files,
        TimeProvider time)
    {
        _accounts = accounts;
        _signUp = signUp;
        _legalPage = legalPage;
        _mail = mail;
        _connections = connections;
        _inactiveAccounts = inactiveAccounts;
        _files = files;
        _time = time;
    }

    public async Task<AdministrationState> ReadAsync(CancellationToken cancellationToken)
    {
        return new AdministrationState(
            await _accounts.ListWaitingAsync(cancellationToken),
            await _accounts.ListInvitesAsync(cancellationToken),
            _signUp.Current,
            _legalPage.Information,
            _mail.Settings,
            _connections.MostPerAddress,
            await _inactiveAccounts.ReadMonthsAsync(cancellationToken),
            _files.IsDiskNearlyFull);
    }

    public async Task<AdministrationError> SaveSignUpAsync(
        AccountId nodeAdmin,
        SignUpSettings settings,
        CancellationToken cancellationToken)
    {
        if (!settings.IsAllowed())
        {
            return AdministrationError.InvalidSignUpSettings;
        }

        if (!settings.FitsTo(_legalPage.Information))
        {
            return AdministrationError.LegalInformationIncomplete;
        }

        await _signUp.SaveAsync(settings, cancellationToken, Log(nodeAdmin, "sign-up"));
        return AdministrationError.None;
    }

    public async Task<AdministrationError> SaveLegalAsync(
        AccountId nodeAdmin,
        LegalInformation information,
        CancellationToken cancellationToken)
    {
        LegalInformation? tidy = information.Tidy();
        if (tidy is null)
        {
            return AdministrationError.InvalidLegalInformation;
        }

        if (!_signUp.Current.FitsTo(tidy))
        {
            return AdministrationError.LegalInformationIncomplete;
        }

        await _legalPage.SaveAsync(tidy, cancellationToken, Log(nodeAdmin, "legal information"));
        return AdministrationError.None;
    }

    public async Task<AdministrationError> SaveConnectionLimitAsync(
        AccountId nodeAdmin,
        int mostPerAddress,
        CancellationToken cancellationToken)
    {
        if (!ConnectionRule.IsAllowed(mostPerAddress))
        {
            return AdministrationError.InvalidConnectionLimit;
        }

        await _connections.SaveAsync(
            mostPerAddress,
            cancellationToken,
            Log(nodeAdmin, $"connections per address: {mostPerAddress}"));
        return AdministrationError.None;
    }

    /// <summary>Changes after how many months without use an account is deleted.</summary>
    public async Task<AdministrationError> SaveInactivityAsync(
        AccountId nodeAdmin,
        int months,
        CancellationToken cancellationToken)
    {
        if (!InactivityRule.IsAllowed(months))
        {
            return AdministrationError.InvalidInactivity;
        }

        await _inactiveAccounts.SaveMonthsAsync(
            months,
            cancellationToken,
            Log(nodeAdmin, $"months until unused accounts are deleted: {months}"));

        // The privacy notice names the number.
        await _legalPage.LoadAsync(cancellationToken);
        return AdministrationError.None;
    }

    /// <summary>Returns what writes the change into the log of the Node.</summary>
    private Action<SqliteConnection> Log(AccountId nodeAdmin, string subject)
    {
        var entry = new ActionEntry(LoggedAction.NodeSettingsChanged, nodeAdmin, Subject: subject);
        return connection => connection.LogForNode(entry, _time);
    }
}
