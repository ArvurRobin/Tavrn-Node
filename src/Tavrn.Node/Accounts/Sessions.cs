using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>Knows who is logged in on which device.</summary>
internal sealed class Sessions
{
    /// <summary>A session ends when its device does not use it for this time.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    // Nobody has more devices. It stops one account from filling the database.
    private const int MostPerAccount = 50;
    private const int LongestDeviceName = 64;

    // Browsers calculate with larger numbers inexactly.
    private const long LargestId = (1L << 53) - 1;

    // Saves a write to the disk for nearly every request, and keeps no exact record of when people are online.
    private static readonly TimeSpan s_exactness = TimeSpan.FromDays(1);

    private readonly Database _database;
    private readonly TimeProvider _time;

    public Sessions(Database database, TimeProvider time)
    {
        _database = database;
        _time = time;
    }

    /// <summary>Returns the time of last use at which a session is just too old.</summary>
    public static long FindEarliestUse(DateTimeOffset now)
    {
        return (now - Lifetime).ToUnixTimeMilliseconds();
    }

    /// <summary>Logs a device in. Whether the person may do so is checked before, within the same change.</summary>
    /// <returns>The key for the device.</returns>
    public SessionKey Start(SqliteConnection connection, AccountId account, string deviceName)
    {
        var key = SessionKey.Create();
        long id = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long))) & LargestId;
        long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        SessionStore.RemoveOldest(connection, account, MostPerAccount - 1);
        SessionStore.Add(connection, id, key.Hash(), account, TidyDeviceName(deviceName), now);
        AccountDeletionStore.SetLastUsed(connection, account, now);
        return key;
    }

    /// <summary>Returns who is logged in with this key.</summary>
    /// <returns>
    /// The session, or nothing if it has ended. It is renewed if this is its first use for a day.
    /// </returns>
    public async Task<(Session? Session, bool IsRenewed)> FindAsync(SessionKey key, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _time.GetUtcNow();
        Session? session = await _database.ReadAsync(
            connection => SessionStore.Find(connection, key.Hash(), FindEarliestUse(now)),
            cancellationToken);

        if (session is null || now - DateTimeOffset.FromUnixTimeMilliseconds(session.LastUsedAt) < s_exactness)
        {
            return (session, false);
        }

        await _database.WriteAsync(
            connection => Renew(connection, session, now.ToUnixTimeMilliseconds()),
            cancellationToken);
        return (session, true);
    }

    public async Task<IReadOnlyList<SessionInfo>> ListAsync(AccountId account, CancellationToken cancellationToken)
    {
        long earliestUse = FindEarliestUse(_time.GetUtcNow());
        return await _database.ReadAsync(
            connection => SessionStore.List(connection, account, earliestUse),
            cancellationToken);
    }

    /// <summary>Logs out the device that asks for it.</summary>
    public async Task EndAsync(Session session, CancellationToken cancellationToken)
    {
        await _database.WriteAsync(
            connection => SessionStore.Remove(connection, session.Account, session.Id),
            cancellationToken);
    }

    /// <summary>
    /// Marks a session as used that stays connected for days, so that it does not end while someone uses it.
    /// </summary>
    /// <returns>False if it has ended in the meantime.</returns>
    public async Task<bool> RenewAsync(Session session, CancellationToken cancellationToken)
    {
        long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        return await _database.WriteAsync(connection => Renew(connection, session, now), cancellationToken) > 0;
    }

    /// <returns>How many sessions were renewed, which is none if it has ended in the meantime.</returns>
    private static int Renew(SqliteConnection connection, Session session, long now)
    {
        AccountDeletionStore.SetLastUsed(connection, session.Account, now);
        return SessionStore.SetLastUsed(connection, session.Id, now);
    }

    private static string TidyDeviceName(string name)
    {
        string tidy = string.Concat(name.Where(letter => !char.IsControl(letter))).Trim();
        if (tidy == "")
        {
            return "Unknown device";
        }

        return tidy.Length <= LongestDeviceName ? tidy : tidy[..LongestDeviceName];
    }
}
