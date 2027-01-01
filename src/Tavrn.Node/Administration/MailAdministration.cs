using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Mail;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>Lets Node Admins choose through which mail server the Node sends emails, and test it.</summary>
internal sealed class MailAdministration
{
    private const int LongestPassword = 1_000;

    private readonly NodeMail _mail;
    private readonly SecondFactor _secondFactor;
    private readonly TimeProvider _time;

    public MailAdministration(NodeMail mail, SecondFactor secondFactor, TimeProvider time)
    {
        _mail = mail;
        _secondFactor = secondFactor;
        _time = time;
    }

    public async Task<AdministrationProblem> SaveAsync(
        Session nodeAdmin,
        SaveMailRequest request,
        CancellationToken cancellationToken)
    {
        MailSettings? settings = request.Settings.Tidy();
        if (settings is null || request.Password.Length > LongestPassword)
        {
            return new AdministrationProblem(AdministrationError.InvalidMailSettings);
        }

        bool keepsPassword = request.Password == "" && settings.Username != "";
        if (keepsPassword && !settings.HasSameLoginAs(_mail.Settings))
        {
            return new AdministrationProblem(AdministrationError.MailPasswordNeeded);
        }

        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            nodeAdmin.Account,
            request.Code,
            connection =>
            {
                _mail.Write(connection, settings, keepsPassword ? null : request.Password);
                Log(connection, nodeAdmin.Account);
            },
            cancellationToken);
        await _mail.LoadAsync(cancellationToken);
        return AdministrationProblem.From(confirmation);
    }

    public async Task<(AdministrationProblem Problem, TestedMail? Tested)> TestAsync(
        TestMailRequest request,
        CancellationToken cancellationToken)
    {
        if (!EmailAddress.IsAllowed(request.Recipient))
        {
            return (new AdministrationProblem(AdministrationError.InvalidEmail), null);
        }

        MailResult result = await _mail.SendAsync(
            (nodeName, _) => MailTexts.Test(request.Recipient, nodeName),
            cancellationToken);
        return (new AdministrationProblem(AdministrationError.None), new TestedMail(result));
    }

    /// <summary>Forgets the mail server and its password.</summary>
    public async Task RemoveAsync(AccountId nodeAdmin, CancellationToken cancellationToken)
    {
        await _mail.RemoveAsync(cancellationToken, connection => Log(connection, nodeAdmin));
    }

    private void Log(SqliteConnection connection, AccountId nodeAdmin)
    {
        var entry = new ActionEntry(LoggedAction.NodeSettingsChanged, nodeAdmin, Subject: "mail server");
        connection.LogForNode(entry, _time);
    }
}
