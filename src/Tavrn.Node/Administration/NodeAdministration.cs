using Tavrn.Node.Accounts;
using Tavrn.Node.Legal;
using Tavrn.Node.Mail;
using Tavrn.Node.SignUp;
using Tavrn.Node.Web;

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

    public NodeAdministration(
        AccountAdministration accounts,
        SignUpPolicy signUp,
        LegalPage legalPage,
        NodeMail mail,
        ConnectionRule connections,
        InactiveAccounts inactiveAccounts)
    {
        _accounts = accounts;
        _signUp = signUp;
        _legalPage = legalPage;
        _mail = mail;
        _connections = connections;
        _inactiveAccounts = inactiveAccounts;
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
            await _inactiveAccounts.ReadMonthsAsync(cancellationToken));
    }

    public async Task<AdministrationError> SaveSignUpAsync(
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

        await _signUp.SaveAsync(settings, cancellationToken);
        return AdministrationError.None;
    }

    public async Task<AdministrationError> SaveLegalAsync(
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

        await _legalPage.SaveAsync(tidy, cancellationToken);
        return AdministrationError.None;
    }

    public async Task<AdministrationError> SaveConnectionLimitAsync(
        int mostPerAddress,
        CancellationToken cancellationToken)
    {
        if (!ConnectionRule.IsAllowed(mostPerAddress))
        {
            return AdministrationError.InvalidConnectionLimit;
        }

        await _connections.SaveAsync(mostPerAddress, cancellationToken);
        return AdministrationError.None;
    }

    /// <summary>Changes after how many months without use an account is deleted.</summary>
    public async Task<AdministrationError> SaveInactivityAsync(int months, CancellationToken cancellationToken)
    {
        if (!InactivityRule.IsAllowed(months))
        {
            return AdministrationError.InvalidInactivity;
        }

        await _inactiveAccounts.SaveMonthsAsync(months, cancellationToken);

        // The privacy notice names the number.
        await _legalPage.LoadAsync(cancellationToken);
        return AdministrationError.None;
    }
}
