using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>What Node Admins do with the accounts of other people. Each action checks who asks for it.</summary>
/// <remarks>Apps and browsers can only reach these actions once the login exists.</remarks>
internal sealed class AccountAdministration
{
    /// <summary>An unused invitation is deleted after this time.</summary>
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(30);

    private readonly Database _database;
    private readonly TimeProvider _time;

    public AccountAdministration(Database database, TimeProvider time)
    {
        _database = database;
        _time = time;
    }

    /// <summary>Creates an invitation for one person.</summary>
    /// <param name="nodeAdmin">Who asks for it.</param>
    /// <param name="username">
    /// Creates the account under this name. Its owner chooses the password and the second factor with the
    /// invitation, so that nobody else ever knows them. Without a name, the person also chooses the name.
    /// </param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <returns>The code, which cannot be shown again, or the reason why there is none.</returns>
    public async Task<(AccountActionError Error, OneTimeCode? Code)> CreateInviteAsync(
        AccountId nodeAdmin,
        string? username,
        CancellationToken cancellationToken)
    {
        if (username is not null && !Username.IsAllowed(username))
        {
            return (AccountActionError.InvalidUsername, null);
        }

        var code = OneTimeCode.Create();
        AccountActionError error = await RunAsync(nodeAdmin, AddInvite, cancellationToken);
        return error == AccountActionError.None ? (error, code) : (error, null);

        AccountActionError AddInvite(SqliteConnection connection)
        {
            DateTimeOffset now = _time.GetUtcNow();
            NodeInviteStore.RemoveExpired(connection, now.ToUnixTimeMilliseconds());
            if (username is not null && IsTaken(connection, username, now.ToUnixTimeMilliseconds()))
            {
                return AccountActionError.UsernameTaken;
            }

            long expiresAt = (now + InviteLifetime).ToUnixTimeMilliseconds();
            NodeInviteStore.Add(connection, code.Hash(), username, expiresAt);
            return AccountActionError.None;
        }
    }

    /// <summary>Lets someone who has signed up use the account.</summary>
    public Task<AccountActionError> ApproveAsync(
        AccountId nodeAdmin,
        AccountId account,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            nodeAdmin,
            connection => AccountStore.Approve(connection, account)
                ? AccountActionError.None
                : AccountActionError.NotFound,
            cancellationToken);
    }

    /// <summary>Deletes an account that waits for approval, with everything stored about it.</summary>
    public Task<AccountActionError> RefuseAsync(
        AccountId nodeAdmin,
        AccountId account,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            nodeAdmin,
            connection => AccountStore.RemoveWaiting(connection, account)
                ? AccountActionError.None
                : AccountActionError.NotFound,
            cancellationToken);
    }

    private static bool IsTaken(SqliteConnection connection, string username, long now)
    {
        return AccountStore.HasUsername(connection, username)
            || NodeInviteStore.IsReserved(connection, username, now);
    }

    /// <summary>Checks the right within the change itself, so it cannot be lost in between.</summary>
    private async Task<AccountActionError> RunAsync(
        AccountId nodeAdmin,
        Func<SqliteConnection, AccountActionError> action,
        CancellationToken cancellationToken)
    {
        return await _database.WriteAsync(
            connection => AccountStore.IsNodeAdmin(connection, nodeAdmin)
                ? action(connection)
                : AccountActionError.NotAllowed,
            cancellationToken);
    }
}
