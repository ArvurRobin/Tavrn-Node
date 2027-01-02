using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Chat;
using Tavrn.Node.Repositories;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>
/// What Node Admins do with the data of people who cannot do it themselves any more, because their account is suspended
/// or already deleted. Only right if the person has asked for it.
/// </summary>
internal sealed class AccountDataAdministration
{
    private readonly SecondFactor _secondFactor;
    private readonly TimeProvider _time;

    public AccountDataAdministration(SecondFactor secondFactor, TimeProvider time)
    {
        _secondFactor = secondFactor;
        _time = time;
    }

    /// <summary>Allows the export of a suspended account, and writes that into the log.</summary>
    public Task<AdministrationProblem> AllowExportAsync(
        AccountId nodeAdmin,
        ConfirmedAccountRequest request,
        CancellationToken cancellationToken)
    {
        return ConfirmAsync(
            LoggedAction.AccountDataExported,
            nodeAdmin,
            request,
            AccountCareStore.IsSuspended,
            cancellationToken);
    }

    /// <summary>Deletes the messages of an account that was deleted without them.</summary>
    public Task<AdministrationProblem> DeleteMessagesAsync(
        AccountId nodeAdmin,
        ConfirmedAccountRequest request,
        CancellationToken cancellationToken)
    {
        return ConfirmAsync(
            LoggedAction.AccountMessagesDeleted,
            nodeAdmin,
            request,
            (connection, account) =>
            {
                if (!AccountDeletionStore.HideMessagesOfEmpty(connection, account))
                {
                    return false;
                }

                MessageRemovals.AddAuthor(connection, account, server: null);
                ItemActions.RemoveAllOf(connection, account, server: null);
                Memberships.AnnounceMessages(connection, account);
                return true;
            },
            cancellationToken);
    }

    private async Task<AdministrationProblem> ConfirmAsync(
        LoggedAction action,
        AccountId nodeAdmin,
        ConfirmedAccountRequest request,
        Func<SqliteConnection, AccountId, bool> tryChange,
        CancellationToken cancellationToken)
    {
        var account = new AccountId(request.AccountId);
        AccountActionError error = AccountActionError.None;
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            nodeAdmin,
            request.Code,
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, nodeAdmin))
                {
                    error = AccountActionError.NotAllowed;
                }
                else if (!tryChange(connection, account))
                {
                    error = AccountActionError.NotFound;
                }
                else
                {
                    connection.LogForNode(new ActionEntry(action, nodeAdmin, Account: account), _time);
                }
            },
            cancellationToken);
        return confirmation.IsConfirmed ? AdministrationProblem.From(error) : AdministrationProblem.From(confirmation);
    }
}
