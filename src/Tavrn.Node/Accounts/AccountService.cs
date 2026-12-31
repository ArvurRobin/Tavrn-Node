using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>Creates accounts, and protects their secrets before they reach the database.</summary>
internal sealed class AccountService : IAccounts
{
    private readonly Database _database;
    private readonly PasswordHasher _passwords;
    private readonly SecretBox _secrets;
    private readonly TimeProvider _time;

    public AccountService(Database database, PasswordHasher passwords, NodeKeys keys, TimeProvider time)
    {
        _database = database;
        _passwords = passwords;
        _secrets = new SecretBox(keys.SecretsKey);
        _time = time;
    }

    public async Task<bool> HasNodeAdminAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(AccountStore.HasNodeAdmin, cancellationToken);
    }

    public async Task<bool> TryCreateFirstNodeAdminAsync(NewAccount account, CancellationToken cancellationToken)
    {
        byte[] passwordHash = await _passwords.HashAsync(account.Password, cancellationToken);
        return await _database.WriteAsync(
            connection =>
            {
                // Checked inside the change itself. Two people who finish the setup at the same moment cannot both win.
                if (AccountStore.HasNodeAdmin(connection))
                {
                    return false;
                }

                Add(connection, account, passwordHash, isNodeAdmin: true, isWaiting: false);
                return true;
            },
            cancellationToken);
    }

    public async Task<bool> IsUsernameFreeAsync(string username, CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(connection => IsFree(connection, username), cancellationToken);
    }

    public async Task<NodeInvite?> FindInviteAsync(OneTimeCode code, CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(
            connection => NodeInviteStore.Find(connection, code.Hash(), GetNow()),
            cancellationToken);
    }

    public async Task<SignUpResult> SignUpAsync(
        NewAccount account,
        bool isWaiting,
        CancellationToken cancellationToken)
    {
        byte[] passwordHash = await _passwords.HashAsync(account.Password, cancellationToken);
        return await _database.WriteAsync(
            connection =>
            {
                if (!IsFree(connection, account.Username))
                {
                    return SignUpResult.UsernameTaken;
                }

                Add(connection, account, passwordHash, isNodeAdmin: false, isWaiting);
                return SignUpResult.Created;
            },
            cancellationToken);
    }

    public async Task<SignUpResult> SignUpWithInviteAsync(
        NewAccount account,
        OneTimeCode invite,
        CancellationToken cancellationToken)
    {
        byte[] passwordHash = await _passwords.HashAsync(account.Password, cancellationToken);
        return await _database.WriteAsync(
            connection =>
            {
                // Looked up again inside the change, so that two people cannot use the same invitation.
                NodeInvite? found = NodeInviteStore.Find(connection, invite.Hash(), GetNow());
                if (found is null || !IsFor(found, account.Username))
                {
                    return SignUpResult.InvalidInvite;
                }

                if (found.Username is null && !IsFree(connection, account.Username))
                {
                    return SignUpResult.UsernameTaken;
                }

                NodeInviteStore.Remove(connection, invite.Hash());
                Add(connection, account, passwordHash, isNodeAdmin: false, isWaiting: false);
                return SignUpResult.Created;
            },
            cancellationToken);
    }

    private static bool IsFor(NodeInvite invite, string username)
    {
        return invite.Username is null || invite.Username.Equals(username, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsFree(SqliteConnection connection, string username)
    {
        return !AccountStore.HasUsername(connection, username)
            && !NodeInviteStore.IsReserved(connection, username, GetNow());
    }

    private void Add(
        SqliteConnection connection,
        NewAccount account,
        byte[] passwordHash,
        bool isNodeAdmin,
        bool isWaiting)
    {
        AccountId id = AccountStore.ChooseId(connection);
        AccountStore.AddAccount(
            connection,
            new AccountRow(id, account.Username, passwordHash, isNodeAdmin, isWaiting, GetNow()));
        AccountStore.AddAuthenticator(connection, id, Seal(account.Authenticator, id), account.UsedStep);
        foreach (OneTimeCode code in account.BackupCodes)
        {
            AccountStore.AddBackupCode(connection, id, code.Hash());
        }
    }

    private byte[] Seal(AuthenticatorSecret authenticator, AccountId id)
    {
        return _secrets.Seal(authenticator.Bytes, $"authenticator of account {id}");
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
