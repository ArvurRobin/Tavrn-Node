using Tavrn.Node.Accounts;
using Tavrn.Node.Legal;
using Tavrn.Node.Mail;
using Tavrn.Node.SignUp;

namespace Tavrn.Node.Administration;

/// <summary>Everything the page for Node Admins shows.</summary>
/// <param name="WaitingAccounts">Accounts to approve or refuse.</param>
/// <param name="Invites">Invitations nobody has used yet.</param>
/// <param name="SignUp">How people get an account.</param>
/// <param name="Legal">What the Node Admin has added to the legal information page.</param>
/// <param name="Mail">How the Node sends emails, without the password. Nothing if it does not.</param>
/// <param name="ConnectionsPerAddress">How many connections one IP address can hold at once.</param>
/// <param name="InactiveMonths">After how many months without use an account is deleted.</param>
/// <param name="IsDiskNearlyFull">Whether the Node refuses files, to keep the last space for everything else.</param>
internal sealed record AdministrationState(
    IReadOnlyList<WaitingAccount> WaitingAccounts,
    IReadOnlyList<OpenInvite> Invites,
    SignUpSettings SignUp,
    LegalInformation Legal,
    MailSettings? Mail,
    int ConnectionsPerAddress,
    int InactiveMonths,
    bool IsDiskNearlyFull);
