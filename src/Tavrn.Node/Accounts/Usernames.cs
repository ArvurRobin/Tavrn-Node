using Microsoft.Data.Sqlite;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Accounts;

/// <summary>Knows which usernames are free, and changes them.</summary>
internal static class Usernames
{
    /// <summary>
    /// An earlier name stays reserved for this time, so that nobody can take it and pretend to be its former owner.
    /// No 6 months are longer than this.
    /// </summary>
    public static readonly TimeSpan ReservationTime = TimeSpan.FromDays(184);

    /// <summary>
    /// After a change, the name stays the same for this time. Otherwise one person could reserve all good names by
    /// changing the own name again and again.
    /// </summary>
    public static readonly TimeSpan ChangePause = TimeSpan.FromDays(31);

    /// <summary>
    /// Tells whether nobody has this name, no Node Admin keeps it for someone, and nobody had it a short time ago.
    /// </summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="username">Upper and lower case count as the same.</param>
    /// <param name="now">Milliseconds since 1970, UTC.</param>
    /// <param name="newOwner">The names that this account had earlier count as free.</param>
    public static bool IsFree(SqliteConnection connection, string username, long now, AccountId? newOwner = null)
    {
        AccountId? earlierOwner = ReservedUsernameStore.FindOwner(connection, username, now);
        return !AccountStore.HasUsername(connection, username)
            && !NodeInviteStore.IsReserved(connection, username, now)
            && (earlierOwner is null || earlierOwner == newOwner);
    }

    /// <summary>Tells from when on the account can change its name again, or nothing if it can do so now.</summary>
    /// <remarks>
    /// Every change reserves the old name, so the newest reservation shows when it was. Nothing more has to be stored.
    /// </remarks>
    public static DateTimeOffset? FindNextChange(SqliteConnection connection, AccountId account, DateTimeOffset now)
    {
        if (ReservedUsernameStore.FindLastEnd(connection, account) is not long lastEnd)
        {
            return null;
        }

        DateTimeOffset nextChange = DateTimeOffset.FromUnixTimeMilliseconds(lastEnd) - ReservationTime + ChangePause;
        return nextChange > now ? nextChange : null;
    }

    /// <summary>Gives an account a new name and reserves the old one for it.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="account">Must be in use.</param>
    /// <param name="username">Must be allowed, see <see cref="Username"/>.</param>
    /// <param name="now">The current time.</param>
    public static RenameResult Change(
        SqliteConnection connection,
        AccountId account,
        string username,
        DateTimeOffset now)
    {
        // Read here, because another device may have changed the name a moment ago.
        string oldName = AccountStore.ReadUsername(connection, account);
        if (oldName.Equals(username, StringComparison.OrdinalIgnoreCase))
        {
            // Only other capital letters. It stays the same name, so this does not count as a change.
            Set(connection, account, username);
            return RenameResult.Renamed;
        }

        if (FindNextChange(connection, account, now) is not null)
        {
            return RenameResult.TooManyChanges;
        }

        long nowMs = now.ToUnixTimeMilliseconds();
        if (!IsFree(connection, username, nowMs, account))
        {
            return RenameResult.UsernameTaken;
        }

        // The new name may be an earlier one of this account.
        ReservedUsernameStore.RemoveExpired(connection, nowMs);
        ReservedUsernameStore.Remove(connection, username);
        ReservedUsernameStore.Add(connection, oldName, account, (now + ReservationTime).ToUnixTimeMilliseconds());
        Set(connection, account, username);
        return RenameResult.Renamed;
    }

    private static void Set(SqliteConnection connection, AccountId account, string username)
    {
        AccountStore.SetUsername(connection, account, username);
        EventLog.Add(connection, EventKind.AccountChanged, account);
        Memberships.Announce(connection, account);
    }
}
