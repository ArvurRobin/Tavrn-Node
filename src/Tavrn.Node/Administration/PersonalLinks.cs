using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Mail;

namespace Tavrn.Node.Administration;

/// <summary>
/// Brings links to people: by email if there is an address and the email could be sent. Otherwise the Node Admin gets
/// the link and passes it on.
/// </summary>
internal sealed class PersonalLinks
{
    private readonly AccountAdministration _accounts;
    private readonly AccountCare _care;
    private readonly NodeMail _mail;

    public PersonalLinks(AccountAdministration accounts, AccountCare care, NodeMail mail)
    {
        _accounts = accounts;
        _care = care;
        _mail = mail;
    }

    /// <summary>Invites one person to the Node.</summary>
    public async Task<(AdministrationProblem Problem, CreatedLink? Link)> InviteAsync(
        Session nodeAdmin,
        CreateInviteRequest request,
        CancellationToken cancellationToken)
    {
        string? username = request.Username == "" ? null : request.Username;
        string? email = request.Email == "" ? null : request.Email;
        (AccountActionError error, OneTimeCode? code) =
            await _accounts.CreateInviteAsync(nodeAdmin.Account, username, email, cancellationToken);
        if (code is null)
        {
            return (AdministrationProblem.From(error), null);
        }

        CreatedLink link = await DeliverAsync(
            code,
            email,
            (recipient, nodeName, nodeAddress) => MailTexts.Invite(
                recipient,
                nodeName,
                nodeAddress,
                code,
                AccountAdministration.InviteLifetime),
            cancellationToken);
        return (AdministrationProblem.From(error), link);
    }

    /// <summary>Resets the login of someone who has lost the password or the second factor.</summary>
    public async Task<(AdministrationProblem Problem, CreatedLink? Link)> ResetLoginAsync(
        Session nodeAdmin,
        ConfirmedAccountRequest request,
        CancellationToken cancellationToken)
    {
        ResetResult reset = await _care.ResetLoginAsync(
            nodeAdmin.Account,
            new AccountId(request.AccountId),
            request.Code,
            cancellationToken);
        if (reset.Code is null)
        {
            return (AdministrationProblem.From(reset.Error, reset.Wait), null);
        }

        CreatedLink link = await DeliverAsync(
            reset.Code,
            reset.Owner?.Email,
            (recipient, nodeName, nodeAddress) => MailTexts.LoginReset(
                recipient,
                nodeName,
                nodeAddress,
                reset.Code,
                AccountCare.ResetLifetime),
            cancellationToken);
        return (AdministrationProblem.From(reset.Error), link);
    }

    private async Task<CreatedLink> DeliverAsync(
        OneTimeCode code,
        string? email,
        Func<string, string, string, MailMessage> compose,
        CancellationToken cancellationToken)
    {
        if (email is null)
        {
            return new CreatedLink(code.Reveal(), Mail: null);
        }

        MailResult result = await _mail.SendAsync(
            (nodeName, nodeAddress) => compose(email, nodeName, nodeAddress),
            cancellationToken);
        return new CreatedLink(result == MailResult.Sent ? null : code.Reveal(), result);
    }
}
