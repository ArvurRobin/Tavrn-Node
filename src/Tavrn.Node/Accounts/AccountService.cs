using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Accounts;

/// <summary>Creates accounts, and protects their secrets before they reach the database.</summary>
internal sealed class AccountService : IAccounts
{
    private readonly Database _database;
    private readonly PasswordHasher _passwords;
    private readonly AuthenticatorSafe _safe;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public AccountService(
        Database database,
        PasswordHasher passwords,
        NodeKeys keys,
        Permissions permissions,
        TimeProvider time)
    {
        _database = database;
        _passwords = passwords;
        _safe = new AuthenticatorSafe(keys);
        _permissions = permissions;
        _time = time;
    }

    public async Task<bool> HasNodeAdminAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(AccountStore.HasNodeAdmin, cancellationToken);
    }

    public async Task<bool> TryCreateFirstNodeAdminAsync(
        NewAccount account,
        string? serverName,
        CancellationToken cancellationToken)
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

                AccountId id = Add(connection, account, passwordHash, isNodeAdmin: true, isWaiting: false);
                if (serverName is not null)
                {
                    var server = new CreateServerRequest
                    {
                        Name = serverName,
                        DisplayName = serverName,
                        IsListed = true,
                        JoinMode = JoinMode.Open,
                    };
                    ServerCreation.Create(connection, id, server, GetNow());
                }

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

    public async Task<ServerPreview?> FindServerInviteAsync(OneTimeCode code, CancellationToken cancellationToken)
    {
        try
        {
            Reply reply = await _database.ReadAsync(
                connection => Joining.Preview(connection, default, id: null, code.Reveal(), GetNow()),
                cancellationToken);
            return reply.ServerPreview;
        }
        catch (RefusedException)
        {
            return null;
        }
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

    public async Task<SignUpResult> SignUpWithServerInviteAsync(
        NewAccount account,
        OneTimeCode invite,
        CancellationToken cancellationToken)
    {
        byte[] passwordHash = await _passwords.HashAsync(account.Password, cancellationToken);
        var request = new JoinServerRequest { InviteCode = invite.Reveal(), AcceptsRules = true };
        try
        {
            return await _database.WriteAsync(
                connection =>
                {
                    if (!IsFree(connection, account.Username))
                    {
                        return SignUpResult.UsernameTaken;
                    }

                    AccountId id = Add(connection, account, passwordHash, isNodeAdmin: false, isWaiting: false);

                    // If the invitation was used up in the meantime, this undoes the account as well.
                    Joining.Join(connection, _permissions, id, id: null, request, GetNow());
                    return SignUpResult.Created;
                },
                cancellationToken);
        }
        catch (RefusedException)
        {
            return SignUpResult.InvalidInvite;
        }
    }

    /// <summary>Stores an account whose password is already hashed, as part of a larger change.</summary>
    public AccountId Add(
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
        SecondFactorStore.AddAuthenticator(connection, id, _safe.Seal(account.Authenticator, id), account.UsedStep);
        SecondFactorStore.AddBackupCodes(connection, id, account.BackupCodes);
        return id;
    }

    private static bool IsFor(NodeInvite invite, string username)
    {
        return invite.Username is null || invite.Username.Equals(username, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsFree(SqliteConnection connection, string username)
    {
        return Usernames.IsFree(connection, username, GetNow());
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
