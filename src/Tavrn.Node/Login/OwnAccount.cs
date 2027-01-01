using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Identity;
using Tavrn.Node.Mail;
using Tavrn.Node.Storage;
using Tavrn.Protocol;

namespace Tavrn.Node.Login;

/// <summary>
/// What people who are logged in can see and change about their own account. Each change needs the second factor
/// again, so a device left unlocked is not enough to take over an account.
/// </summary>
internal sealed class OwnAccount
{
    private readonly Database _database;
    private readonly PasswordHasher _passwords;
    private readonly SecondFactor _secondFactor;
    private readonly Sessions _sessions;
    private readonly AuthenticatorTicket _ticket;
    private readonly AuthenticatorSafe _safe;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;

    public OwnAccount(
        Database database,
        PasswordHasher passwords,
        SecondFactor secondFactor,
        Sessions sessions,
        AuthenticatorTicket ticket,
        NodeKeys keys,
        NodeMail mail,
        TimeProvider time)
    {
        _database = database;
        _passwords = passwords;
        _secondFactor = secondFactor;
        _sessions = sessions;
        _ticket = ticket;
        _safe = new AuthenticatorSafe(keys);
        _mail = mail;
        _time = time;
    }

    public async Task<AccountState> ReadAsync(Session session, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _time.GetUtcNow();
        (DateTimeOffset? nextUsernameChange, string nodeName, string? email, long backupCodes) =
            await _database.ReadAsync(
                connection => (
                    Usernames.FindNextChange(connection, session.Account, now),
                    NodeSettingsTable.ReadDisplayName(connection),
                    AccountEmailStore.Read(connection, session.Account),
                    SecondFactorStore.CountBackupCodes(connection, session.Account)),
                cancellationToken);

        return new AccountState(
            session.Username,
            nextUsernameChange?.ToUnixTimeMilliseconds(),
            nodeName,
            session.IsNodeAdmin,
            email,
            _mail.Settings is not null,
            backupCodes,
            session.Id,
            await _sessions.ListAsync(session.Account, cancellationToken),
            session.Account.Value);
    }

    /// <summary>Logs out one or all other devices.</summary>
    public async Task<LoginProblem> EndSessionsAsync(
        Session session,
        EndSessionsRequest request,
        CancellationToken cancellationToken)
    {
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection => _ = request.SessionId is long sessionId
                ? SessionStore.Remove(connection, session.Account, sessionId)
                : SessionStore.RemoveOthers(connection, session.Account, session.Id),
            cancellationToken);
        return LoginProblem.From(confirmation);
    }

    /// <summary>
    /// Confirms that the owner wants a copy of all data. Changes nothing but the code, which is used up.
    /// </summary>
    public async Task<LoginProblem> AllowExportAsync(
        Session session,
        ExportAccountRequest request,
        CancellationToken cancellationToken)
    {
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            _ =>
            {
            },
            cancellationToken);
        return LoginProblem.From(confirmation);
    }

    /// <summary>Changes the username. All devices stay logged in.</summary>
    /// <param name="session">Who asks.</param>
    /// <param name="request">The new name and the code.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <param name="action">
    /// Names the change if the app may ask for it a second time. The repeat then gets the answer of the first time.
    /// </param>
    public async Task<LoginProblem> ChangeUsernameAsync(
        Session session,
        ChangeUsernameRequest request,
        CancellationToken cancellationToken,
        ActionId? action = null)
    {
        if (!Username.IsAllowed(request.NewUsername))
        {
            return new LoginProblem(LoginError.InvalidUsername);
        }

        RenameResult result = RenameResult.Renamed;
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection => result = Rename(connection, session.Account, request.NewUsername, action),
            cancellationToken,
            wasHandled: connection =>
            {
                long? outcome = action is ActionId id ? HandledActions.Find(connection, session.Account, id) : null;
                result = (RenameResult)(outcome ?? 0);
                return outcome is not null;
            });

        return result switch
        {
            RenameResult.UsernameTaken => new LoginProblem(LoginError.UsernameTaken),
            RenameResult.TooManyChanges => new LoginProblem(LoginError.TooManyUsernames),
            _ => LoginProblem.From(confirmation),
        };
    }

    /// <summary>Changes the password and logs out all other devices.</summary>
    public async Task<LoginProblem> ChangePasswordAsync(
        Session session,
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!PasswordRules.Allows(request.NewPassword))
        {
            return new LoginProblem(LoginError.InvalidPassword);
        }

        byte[] passwordHash = await _passwords.HashAsync(request.NewPassword, cancellationToken);
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection =>
            {
                AccountStore.SetPassword(connection, session.Account, passwordHash);
                SessionStore.RemoveOthers(connection, session.Account, session.Id);
            },
            cancellationToken);
        return LoginProblem.From(confirmation);
    }

    /// <summary>Replaces all backup codes with new ones.</summary>
    public async Task<(LoginProblem Problem, NewBackupCodes? Codes)> ReplaceBackupCodesAsync(
        Session session,
        NewBackupCodesRequest request,
        CancellationToken cancellationToken)
    {
        OneTimeCode[] codes = BackupCodes.Create();
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection =>
            {
                SecondFactorStore.RemoveBackupCodes(connection, session.Account);
                SecondFactorStore.AddBackupCodes(connection, session.Account, codes);
            },
            cancellationToken);
        return confirmation.IsConfirmed
            ? (LoginProblem.None, new NewBackupCodes(BackupCodes.Reveal(codes)))
            : (LoginProblem.From(confirmation), null);
    }

    /// <summary>Creates a new authenticator secret. The current one works until the new one is confirmed.</summary>
    public async Task<NewAuthenticator> PrepareAuthenticatorAsync(
        Session session,
        CancellationToken cancellationToken)
    {
        string nodeName = await _database.ReadAsync(NodeSettingsTable.ReadDisplayName, cancellationToken);
        using var authenticator = AuthenticatorSecret.Create();
        var prepared = PreparedAuthenticator.Create(authenticator, nodeName, session.Username);
        return new NewAuthenticator(prepared, _ticket.Write(authenticator));
    }

    /// <summary>Replaces the authenticator, for example after getting a new phone.</summary>
    public async Task<LoginProblem> ChangeAuthenticatorAsync(
        Session session,
        ChangeAuthenticatorRequest request,
        CancellationToken cancellationToken)
    {
        if (!_ticket.TryRead(request.Ticket, out AuthenticatorSecret? authenticator))
        {
            return new LoginProblem(LoginError.AuthenticatorExpired);
        }

        using (authenticator)
        {
            if (!authenticator.TryUse(request.NewCode, _time.GetUtcNow(), lastUsedStep: 0, out long usedStep))
            {
                return new LoginProblem(LoginError.WrongAuthenticatorCode);
            }

            byte[] sealedSecret = _safe.Seal(authenticator, session.Account);
            Confirmation confirmation = await _secondFactor.ConfirmAsync(
                session.Account,
                request.Code,
                connection =>
                {
                    SecondFactorStore.RemoveAuthenticator(connection, session.Account);
                    SecondFactorStore.AddAuthenticator(connection, session.Account, sealedSecret, usedStep);
                },
                cancellationToken);
            return LoginProblem.From(confirmation);
        }
    }

    /// <summary>
    /// Moves the account into the archive and logs out all devices. The owner can restore it for a while.
    /// </summary>
    public async Task<LoginProblem> DeleteAsync(
        Session session,
        DeleteAccountRequest request,
        CancellationToken cancellationToken)
    {
        ArchiveResult result = ArchiveResult.Archived;
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            session.Account,
            request.Code,
            connection => result = AccountArchive.Add(
                connection,
                session.Account,
                request.DeletesMessages,
                _time.GetUtcNow()),
            cancellationToken);

        return result switch
        {
            ArchiveResult.LastNodeAdmin => new LoginProblem(LoginError.LastNodeAdmin),
            ArchiveResult.OwnsServer => new LoginProblem(LoginError.OwnsServer),
            _ => LoginProblem.From(confirmation),
        };
    }

    private RenameResult Rename(SqliteConnection connection, AccountId account, string newUsername, ActionId? action)
    {
        DateTimeOffset now = _time.GetUtcNow();
        RenameResult result = Usernames.Change(connection, account, newUsername, now);
        if (action is ActionId id)
        {
            // Also if the name was refused, because the code is used up either way.
            HandledActions.Add(connection, account, id, (long)result, now);
        }

        return result;
    }
}
