using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Identity;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Reset;

/// <summary>
/// Leads people to a new password and a new second factor, after a Node Admin has reset their login. The Node Admin
/// never learns either of them.
/// </summary>
internal sealed class LoginReset
{
    private readonly Database _database;
    private readonly PasswordHasher _passwords;
    private readonly AuthenticatorTicket _ticket;
    private readonly AuthenticatorSafe _safe;
    private readonly TimeProvider _time;

    public LoginReset(
        Database database,
        PasswordHasher passwords,
        AuthenticatorTicket ticket,
        NodeKeys keys,
        TimeProvider time)
    {
        _database = database;
        _passwords = passwords;
        _ticket = ticket;
        _safe = new AuthenticatorSafe(keys);
        _time = time;
    }

    /// <summary>Tells whose login can be set with the code from the link.</summary>
    /// <param name="request">What the page has sent.</param>
    /// <param name="isEncrypted">Whether the page was loaded with HTTPS.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task<(ResetError Error, ResetState? State)> StartAsync(
        ResetCodeRequest request,
        bool isEncrypted,
        CancellationToken cancellationToken)
    {
        (AccountOwner? owner, string nodeName) = await FindAsync(request.ResetCode, cancellationToken);
        return owner is null
            ? (ResetError.InvalidCode, null)
            : (ResetError.None, new ResetState(nodeName, owner.Username, isEncrypted));
    }

    /// <summary>Creates an authenticator secret.</summary>
    public async Task<(ResetError Error, PreparedLogin? Prepared)> PrepareAsync(
        ResetCodeRequest request,
        CancellationToken cancellationToken)
    {
        (AccountOwner? owner, string nodeName) = await FindAsync(request.ResetCode, cancellationToken);
        if (owner is null)
        {
            return (ResetError.InvalidCode, null);
        }

        using var authenticator = AuthenticatorSecret.Create();
        var prepared = PreparedAuthenticator.Create(authenticator, nodeName, owner.Username);
        return (ResetError.None, new PreparedLogin(prepared, _ticket.Write(authenticator)));
    }

    /// <summary>Stores the new login and uses up the code.</summary>
    public async Task<(ResetError Error, CompletedReset? Completed)> CompleteAsync(
        CompleteResetRequest request,
        CancellationToken cancellationToken)
    {
        // Checked before the password, whose protection is slow on purpose. Strangers must not be able to cause that.
        (AccountOwner? owner, _) = await FindAsync(request.ResetCode, cancellationToken);
        if (owner is null)
        {
            return (ResetError.InvalidCode, null);
        }

        if (!PasswordRules.Allows(request.Password))
        {
            return (ResetError.InvalidPassword, null);
        }

        if (!_ticket.TryRead(request.Ticket, out AuthenticatorSecret? authenticator))
        {
            return (ResetError.AuthenticatorExpired, null);
        }

        using (authenticator)
        {
            if (!authenticator.TryUse(request.AuthenticatorCode, _time.GetUtcNow(), lastUsedStep: 0, out long usedStep))
            {
                return (ResetError.WrongAuthenticatorCode, null);
            }

            var login = new NewAccount(
                owner.Username,
                request.Password,
                authenticator,
                usedStep,
                BackupCodes.Create());
            bool isSaved = await TrySaveAsync(request.ResetCode, login, cancellationToken);
            return isSaved
                ? (ResetError.None, new CompletedReset(BackupCodes.Reveal(login.BackupCodes)))
                : (ResetError.InvalidCode, null);
        }
    }

    private async Task<(AccountOwner? Owner, string NodeName)> FindAsync(
        string resetCode,
        CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(
            connection => (FindOwner(connection, resetCode), NodeSettingsTable.ReadDisplayName(connection)),
            cancellationToken);
    }

    private AccountOwner? FindOwner(SqliteConnection connection, string resetCode)
    {
        return OneTimeCode.TryRead(resetCode, out OneTimeCode? code)
            ? AccountCareStore.FindReset(connection, code.Hash(), _time.GetUtcNow().ToUnixTimeMilliseconds())
            : null;
    }

    private async Task<bool> TrySaveAsync(string resetCode, NewAccount login, CancellationToken cancellationToken)
    {
        byte[] passwordHash = await _passwords.HashAsync(login.Password, cancellationToken);
        return await _database.WriteAsync(
            connection =>
            {
                // Looked up again inside the change, so that the code cannot be used twice at the same moment.
                AccountOwner? owner = FindOwner(connection, resetCode);
                if (owner is null)
                {
                    return false;
                }

                AccountCareStore.RemoveReset(connection, owner.Id);
                AccountStore.SetPassword(connection, owner.Id, passwordHash);
                byte[] sealedSecret = _safe.Seal(login.Authenticator, owner.Id);
                AccountStore.AddAuthenticator(connection, owner.Id, sealedSecret, login.UsedStep);
                foreach (OneTimeCode backupCode in login.BackupCodes)
                {
                    AccountStore.AddBackupCode(connection, owner.Id, backupCode.Hash());
                }

                return true;
            },
            cancellationToken);
    }
}
