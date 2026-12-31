using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>
/// What Node Admins do with the accounts of others: they find and suspend them, reset the login of people who lost it,
/// and restore deleted accounts. Each change checks who asks for it.
/// </summary>
internal sealed class AccountCare
{
    /// <summary>How long the owner has to choose a new login. After that, a Node Admin has to reset it again.</summary>
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromDays(3);

    // A page of the list. Whoever looks for someone else types more of the name.
    private const int MostListed = 50;

    private const int LongestReason = 500;

    private readonly Database _database;
    private readonly SecondFactor _secondFactor;
    private readonly TimeProvider _time;

    public AccountCare(Database database, SecondFactor secondFactor, TimeProvider time)
    {
        _database = database;
        _secondFactor = secondFactor;
        _time = time;
    }

    /// <summary>Lists accounts, also deleted ones in the archive, whose username begins with a word.</summary>
    /// <remarks>Only for Node Admins. Whoever shows the list checks that.</remarks>
    /// <returns>The accounts, and whether there are more than these.</returns>
    public async Task<(IReadOnlyList<AccountSummary> Accounts, bool HasMore)> SearchAsync(
        string word,
        CancellationToken cancellationToken)
    {
        if (!Username.CanBeginWith(word))
        {
            return ([], false);
        }

        // One more than shown, which tells whether there are more.
        List<AccountSummary> found = await _database.ReadAsync(
            connection => AccountCareStore.Search(connection, word, MostListed + 1),
            cancellationToken);
        return ([.. found.Take(MostListed)], found.Count > MostListed);
    }

    /// <summary>Logs the account out everywhere and refuses its login until the suspension is lifted.</summary>
    /// <param name="nodeAdmin">Who asks for it.</param>
    /// <param name="account">Whom it concerns.</param>
    /// <param name="reason">The owner sees it.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task<AccountActionError> SuspendAsync(
        AccountId nodeAdmin,
        AccountId account,
        string reason,
        CancellationToken cancellationToken)
    {
        string tidyReason = reason.ReplaceLineEndings("\n").Trim();
        if (!IsAllowedReason(tidyReason))
        {
            return AccountActionError.InvalidReason;
        }

        if (account == nodeAdmin)
        {
            return AccountActionError.OwnAccount;
        }

        return await _database.WriteAsync(
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, nodeAdmin))
                {
                    return AccountActionError.NotAllowed;
                }

                if (!AccountCareStore.Suspend(connection, account, tidyReason, GetNow()))
                {
                    return AccountActionError.NotFound;
                }

                SessionStore.RemoveAll(connection, account);
                return AccountActionError.None;
            },
            cancellationToken);
    }

    /// <summary>Lets the owner of a suspended account log in again.</summary>
    public async Task<AccountActionError> LiftSuspensionAsync(
        AccountId nodeAdmin,
        AccountId account,
        CancellationToken cancellationToken)
    {
        return await _database.WriteAsync(
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, nodeAdmin))
                {
                    return AccountActionError.NotAllowed;
                }

                return AccountCareStore.LiftSuspension(connection, account)
                    ? AccountActionError.None
                    : AccountActionError.NotFound;
            },
            cancellationToken);
    }

    /// <summary>Brings a deleted account back from the archive. Only right if its owner has asked for it.</summary>
    public async Task<AccountActionError> RestoreAsync(
        AccountId nodeAdmin,
        AccountId account,
        CancellationToken cancellationToken)
    {
        return await _database.WriteAsync(
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, nodeAdmin))
                {
                    return AccountActionError.NotAllowed;
                }

                return AccountDeletionStore.Restore(connection, account, GetNow())
                    ? AccountActionError.None
                    : AccountActionError.NotFound;
            },
            cancellationToken);
    }

    /// <summary>
    /// Makes the old login worthless at once, and creates a code with which the owner chooses a new one.
    /// </summary>
    /// <param name="nodeAdmin">Who asks for it.</param>
    /// <param name="account">Whose login it is.</param>
    /// <param name="confirmation">
    /// The second factor of the Node Admin. Whoever has the new code can take over the account, so a device left
    /// unlocked must not be enough.
    /// </param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task<ResetResult> ResetLoginAsync(
        AccountId nodeAdmin,
        AccountId account,
        string confirmation,
        CancellationToken cancellationToken)
    {
        if (account == nodeAdmin)
        {
            return new ResetResult(AccountActionError.OwnAccount);
        }

        var result = new ResetResult(AccountActionError.WrongCode);
        Confirmation confirmed = await _secondFactor.ConfirmAsync(
            nodeAdmin,
            confirmation,
            connection => result = Reset(connection, nodeAdmin, account),
            cancellationToken);

        return confirmed.Wait > TimeSpan.Zero
            ? new ResetResult(AccountActionError.TooManyTries, confirmed.Wait)
            : result;
    }

    private static bool IsAllowedReason(string reason)
    {
        return reason.Length is > 0 and <= LongestReason
            && !reason.Any(letter => char.IsControl(letter) && letter != '\n');
    }

    private ResetResult Reset(SqliteConnection connection, AccountId nodeAdmin, AccountId account)
    {
        if (!AccountStore.IsNodeAdmin(connection, nodeAdmin))
        {
            return new ResetResult(AccountActionError.NotAllowed);
        }

        AccountOwner? owner = AccountCareStore.FindOwner(connection, account);
        if (owner is null)
        {
            return new ResetResult(AccountActionError.NotFound);
        }

        var code = OneTimeCode.Create();
        long expiresAt = (_time.GetUtcNow() + ResetLifetime).ToUnixTimeMilliseconds();
        AccountCareStore.ResetLogin(connection, account, code.Hash(), expiresAt);
        return new ResetResult(AccountActionError.None, Code: code, Owner: owner);
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
