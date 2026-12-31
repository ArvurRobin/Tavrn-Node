using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Identity;
using Tavrn.Node.Mail;

namespace Tavrn.Node.Login;

/// <summary>
/// Lets people add an email address to their own account. It is optional, and only used to send them a link after a
/// Node Admin has reset their login. A wrong address would send that link to a stranger, so it has to be confirmed.
/// </summary>
internal sealed class OwnEmail
{
    private readonly Database _database;
    private readonly SecondFactor _secondFactor;
    private readonly NodeMail _mail;
    private readonly EmailTicket _ticket;

    // Stops people from filling the mailbox of someone else: after 5 emails, they have to wait longer for each one.
    private readonly LoginDelay _mailDelay;

    public OwnEmail(
        Database database,
        SecondFactor secondFactor,
        NodeMail mail,
        NodeKeys keys,
        TimeProvider time)
    {
        _database = database;
        _secondFactor = secondFactor;
        _mail = mail;
        _ticket = new EmailTicket(keys, time);
        _mailDelay = new LoginDelay(time);
    }

    /// <summary>Sends a code to the new address. Nothing is stored yet.</summary>
    /// <remarks>
    /// If another account has the address, the email says so instead of containing a code. The answer here is the same,
    /// so that nobody can find out which addresses have an account on this Node.
    /// </remarks>
    public async Task<(LoginProblem Problem, PreparedEmail? Prepared)> PrepareAsync(
        Session session,
        AddEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!EmailAddress.IsAllowed(request.Email))
        {
            return (new LoginProblem(LoginError.InvalidEmail), null);
        }

        bool isTaken = false;
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection => isTaken = AccountEmailStore.IsTaken(connection, request.Email, session.Account),
            cancellationToken);
        if (!confirmation.IsConfirmed)
        {
            return (LoginProblem.From(confirmation), null);
        }

        if (!_mailDelay.TryBegin(session.Account.ToString(), out TimeSpan wait))
        {
            return (new LoginProblem(LoginError.TooManyTries, wait), null);
        }

        var code = OneTimeCode.Create();
        MailResult result = await _mail.SendAsync(
            (nodeName, _) => isTaken
                ? MailTexts.AddressTaken(request.Email, nodeName)
                : MailTexts.ConfirmAddress(request.Email, nodeName, code),
            cancellationToken);
        return result == MailResult.Sent
            ? (LoginProblem.None, new PreparedEmail(_ticket.Write(session.Account, request.Email, code)))
            : (new LoginProblem(LoginError.EmailNotSent), null);
    }

    /// <summary>Stores the address once its owner has shown the code from the email.</summary>
    /// <remarks>The ticket exists only because the second factor was right, so it is not asked for again.</remarks>
    public async Task<LoginProblem> ConfirmAsync(
        Session session,
        ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!_ticket.TryRead(request.Ticket, session.Account, out PendingEmail? email)
            || !email.IsConfirmedBy(request.EmailCode))
        {
            return new LoginProblem(LoginError.WrongEmailCode);
        }

        // Checked again, because two accounts can have received a code for the same address.
        bool isSaved = await _database.WriteAsync(
            connection => !AccountEmailStore.IsTaken(connection, email.Address, session.Account)
                && AccountEmailStore.Write(connection, session.Account, email.Address) == 1,
            cancellationToken);
        return isSaved ? LoginProblem.None : new LoginProblem(LoginError.EmailTaken);
    }

    public async Task<LoginProblem> RemoveAsync(
        Session session,
        RemoveEmailRequest request,
        CancellationToken cancellationToken)
    {
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection => AccountEmailStore.Write(connection, session.Account, email: null),
            cancellationToken);
        return LoginProblem.From(confirmation);
    }
}
