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
        long createdAt = _time.GetUtcNow().ToUnixTimeMilliseconds();

        return await _database.WriteAsync(
            connection =>
            {
                // Checked inside the change itself. Two people who finish the setup at the same moment cannot both win.
                if (AccountStore.HasNodeAdmin(connection))
                {
                    return false;
                }

                AccountId id = AccountStore.ChooseId(connection);
                AccountStore.AddAccount(connection, id, account.Username, passwordHash, isNodeAdmin: true, createdAt);
                AccountStore.AddAuthenticator(connection, id, Seal(account.Authenticator, id), account.UsedStep);
                foreach (OneTimeCode code in account.BackupCodes)
                {
                    AccountStore.AddBackupCode(connection, id, code.Hash());
                }

                return true;
            },
            cancellationToken);
    }

    private byte[] Seal(AuthenticatorSecret authenticator, AccountId id)
    {
        return _secrets.Seal(authenticator.Bytes, $"authenticator of account {id}");
    }
}
