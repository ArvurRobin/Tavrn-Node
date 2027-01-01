using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Mail;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Deletes accounts that nobody has used for a long time, because personal data must not be kept forever. The owners
/// are told before, and can still restore the account from the archive afterwards.
/// </summary>
internal sealed class InactiveAccounts
{
    /// <summary>How long before the deletion the owners are told.</summary>
    public static readonly TimeSpan Notice = TimeSpan.FromDays(30);

    // Mail providers often block a server that suddenly sends hundreds of emails. The rest follows on the next day.
    private const int MostWarnings = 50;

    private readonly Database _database;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;

    public InactiveAccounts(Database database, NodeMail mail, TimeProvider time)
    {
        _database = database;
        _mail = mail;
        _time = time;
    }

    /// <summary>Returns after how many months without use an account is deleted.</summary>
    public async Task<int> ReadMonthsAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(InactivityRule.Read, cancellationToken);
    }

    /// <param name="months">Must be allowed, see <see cref="InactivityRule.IsAllowed"/>.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <param name="alongside">Also runs within the change, for example to write it into the log.</param>
    public async Task SaveMonthsAsync(
        int months,
        CancellationToken cancellationToken,
        Action<SqliteConnection>? alongside = null)
    {
        await _database.WriteAsync(
            connection =>
            {
                AccountDeletionStore.ForgetWarnings(connection);
                alongside?.Invoke(connection);
                return InactivityRule.Write(connection, months);
            },
            cancellationToken);
    }

    /// <summary>Tells the owners of accounts that are deleted soon. Must run about once a day.</summary>
    public async Task WarnAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _time.GetUtcNow();
        (List<AccountOwner> owners, long lastUse) = await _database.ReadAsync(
            connection =>
            {
                long latest = (FindLastUse(connection, now) + Notice).ToUnixTimeMilliseconds();
                return (AccountDeletionStore.ListToWarn(connection, latest, MostWarnings), latest);
            },
            cancellationToken);

        foreach (AccountOwner owner in owners)
        {
            if (!await TryTellAsync(owner, now + Notice, cancellationToken))
            {
                // The others would fail as well. Nothing is deleted without a warning, so tomorrow is early enough.
                return;
            }

            await _database.WriteAsync(
                connection => AccountDeletionStore.SetWarned(
                    connection,
                    owner.Id,
                    lastUse,
                    now.ToUnixTimeMilliseconds()),
                cancellationToken);
        }
    }

    /// <summary>Moves unused accounts whose owners were told early enough into the archive.</summary>
    /// <returns>How many accounts were moved.</returns>
    public static int Archive(SqliteConnection connection, DateTimeOffset now)
    {
        List<AccountId> accounts = AccountDeletionStore.ListUnused(
            connection,
            FindLastUse(connection, now).ToUnixTimeMilliseconds(),
            (now - Notice).ToUnixTimeMilliseconds());

        // One after the other: if all Node Admins are inactive, the last one stays. Owners of Servers stay as well,
        // until a Node Admin has named someone else.
        return accounts.Count(account =>
            AccountArchive.Add(connection, account, deletesMessages: false, now) == ArchiveResult.Archived);
    }

    /// <summary>Returns the time of last use at which an account is just too old.</summary>
    private static DateTimeOffset FindLastUse(SqliteConnection connection, DateTimeOffset now)
    {
        return now.AddMonths(-InactivityRule.Read(connection));
    }

    /// <returns>False if emails do not work at the moment, so that it is worth trying again.</returns>
    private async Task<bool> TryTellAsync(
        AccountOwner owner,
        DateTimeOffset deletedAt,
        CancellationToken cancellationToken)
    {
        if (owner.Email is null)
        {
            // There is no way to reach the person. The privacy notice names the time.
            return true;
        }

        MailResult result = await _mail.SendAsync(
            (nodeName, nodeAddress) => MailTexts.UnusedAccount(owner, nodeName, nodeAddress, deletedAt),
            cancellationToken);
        return result is MailResult.Sent or MailResult.Refused or MailResult.NotSetUp;
    }
}
