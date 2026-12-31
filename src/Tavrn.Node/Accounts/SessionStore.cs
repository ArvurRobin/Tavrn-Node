using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Events;

namespace Tavrn.Node.Accounts;

/// <summary>
/// The only place with SQL for the sessions. Whatever logs a device in or out also adds an event, which ends the live
/// connection of that device.
/// </summary>
internal static class SessionStore
{
    private const string AddSql = """
        INSERT INTO sessions (session_id, key_hash, account_id, device_name, created_at, last_used_at)
        VALUES ($sessionId, $keyHash, $id, $deviceName, $now, $now)
        """;

    private const string FindSql = """
        SELECT session_id, account_id, username, is_node_admin, sessions.last_used_at
        FROM sessions JOIN accounts USING (account_id)
        WHERE key_hash = $keyHash AND sessions.last_used_at > $earliestUse
        """;

    private const string ListSql = """
        SELECT session_id, device_name, created_at, last_used_at FROM sessions
        WHERE account_id = $id AND last_used_at > $earliestUse
        ORDER BY last_used_at DESC, created_at DESC
        """;

    private const string ExistsSql = "SELECT EXISTS (SELECT 1 FROM sessions WHERE session_id = $sessionId)";
    private const string SetLastUsedSql = "UPDATE sessions SET last_used_at = $now WHERE session_id = $sessionId";
    private const string RemoveSql = "DELETE FROM sessions WHERE session_id = $sessionId AND account_id = $id";
    private const string RemoveOthersSql = "DELETE FROM sessions WHERE account_id = $id AND session_id <> $sessionId";
    private const string RemoveAllSql = "DELETE FROM sessions WHERE account_id = $id";
    private const string RemoveUnusedSql = "DELETE FROM sessions WHERE last_used_at <= $earliestUse";

    private const string RemoveOldestSql = """
        DELETE FROM sessions WHERE session_id IN (
            SELECT session_id FROM sessions WHERE account_id = $id
            ORDER BY last_used_at DESC, created_at DESC LIMIT -1 OFFSET $most)
        """;

    public static void Add(
        SqliteConnection connection,
        long sessionId,
        byte[] keyHash,
        AccountId account,
        string deviceName,
        long now)
    {
        connection.Run(
            AddSql,
            ("$sessionId", sessionId),
            ("$keyHash", keyHash),
            ("$id", account.Value),
            ("$deviceName", deviceName),
            ("$now", now));
        EventLog.Add(connection, EventKind.SessionsChanged, account);
    }

    /// <summary>Returns the session with this key, or nothing if it has ended.</summary>
    public static Session? Find(SqliteConnection connection, byte[] keyHash, long earliestUse)
    {
        return connection.ReadFirst(FindSql, ReadSession, ("$keyHash", keyHash), ("$earliestUse", earliestUse));
    }

    /// <summary>Tells whether the device is still logged in.</summary>
    public static bool Exists(SqliteConnection connection, long sessionId)
    {
        return connection.ReadAnswer(ExistsSql, ("$sessionId", sessionId));
    }

    public static List<SessionInfo> List(SqliteConnection connection, AccountId account, long earliestUse)
    {
        return connection.ReadAll(ListSql, ReadInfo, ("$id", account.Value), ("$earliestUse", earliestUse));
    }

    /// <returns>How many rows changed.</returns>
    public static int SetLastUsed(SqliteConnection connection, long sessionId, long now)
    {
        return connection.Run(SetLastUsedSql, ("$sessionId", sessionId), ("$now", now));
    }

    /// <summary>Ends one session, but only if it belongs to this account.</summary>
    /// <returns>How many sessions ended.</returns>
    public static int Remove(SqliteConnection connection, AccountId account, long sessionId)
    {
        int count = connection.Run(RemoveSql, ("$id", account.Value), ("$sessionId", sessionId));
        return Announce(connection, account, count);
    }

    /// <summary>Ends all sessions of the account except this one.</summary>
    /// <returns>How many sessions ended.</returns>
    public static int RemoveOthers(SqliteConnection connection, AccountId account, long sessionId)
    {
        int count = connection.Run(RemoveOthersSql, ("$id", account.Value), ("$sessionId", sessionId));
        return Announce(connection, account, count);
    }

    /// <summary>Logs the account out on all devices.</summary>
    public static void RemoveAll(SqliteConnection connection, AccountId account)
    {
        Announce(connection, account, connection.Run(RemoveAllSql, ("$id", account.Value)));
    }

    /// <summary>Ends the sessions that were unused for the longest time, if there are too many.</summary>
    public static void RemoveOldest(SqliteConnection connection, AccountId account, int most)
    {
        Announce(connection, account, connection.Run(RemoveOldestSql, ("$id", account.Value), ("$most", most)));
    }

    /// <summary>Forgets devices that nobody used. They cannot have a live connection, so no event is needed.</summary>
    /// <returns>How many sessions were deleted.</returns>
    public static int RemoveUnusedSince(SqliteConnection connection, long earliestUse)
    {
        return connection.Run(RemoveUnusedSql, ("$earliestUse", earliestUse));
    }

    private static int Announce(SqliteConnection connection, AccountId account, int count)
    {
        if (count > 0)
        {
            EventLog.Add(connection, EventKind.SessionsChanged, account);
        }

        return count;
    }

    private static Session ReadSession(SqliteDataReader reader)
    {
        return new Session(
            reader.GetInt64(0),
            new AccountId(reader.GetInt64(1)),
            reader.GetString(2),
            reader.GetBoolean(3),
            reader.GetInt64(4));
    }

    private static SessionInfo ReadInfo(SqliteDataReader reader)
    {
        return new SessionInfo(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetInt64(3));
    }
}
