using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>The only place with SQL for the sessions.</summary>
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
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddSql;
        command.Parameters.AddWithValue("$sessionId", sessionId);
        command.Parameters.AddWithValue("$keyHash", keyHash);
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$deviceName", deviceName);
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
    }

    /// <summary>Returns the session with this key, or nothing if it has ended.</summary>
    public static Session? Find(SqliteConnection connection, byte[] keyHash, long earliestUse)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindSql;
        command.Parameters.AddWithValue("$keyHash", keyHash);
        command.Parameters.AddWithValue("$earliestUse", earliestUse);
        using SqliteDataReader reader = command.ExecuteReader();
        return reader.Read()
            ? new Session(
                reader.GetInt64(0),
                new AccountId(reader.GetInt64(1)),
                reader.GetString(2),
                reader.GetInt64(3) == 1,
                reader.GetInt64(4))
            : null;
    }

    public static List<SessionInfo> List(SqliteConnection connection, AccountId account, long earliestUse)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$earliestUse", earliestUse);
        using SqliteDataReader reader = command.ExecuteReader();
        var sessions = new List<SessionInfo>();
        while (reader.Read())
        {
            sessions.Add(new SessionInfo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2),
                reader.GetInt64(3)));
        }

        return sessions;
    }

    /// <returns>How many rows changed.</returns>
    public static int SetLastUsed(SqliteConnection connection, long sessionId, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SetLastUsedSql;
        command.Parameters.AddWithValue("$sessionId", sessionId);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery();
    }

    /// <summary>Ends one session, but only if it belongs to this account.</summary>
    /// <returns>How many sessions ended.</returns>
    public static int Remove(SqliteConnection connection, AccountId account, long sessionId)
    {
        return RunFor(connection, RemoveSql, account, sessionId);
    }

    /// <summary>Ends all sessions of the account except this one.</summary>
    /// <returns>How many sessions ended.</returns>
    public static int RemoveOthers(SqliteConnection connection, AccountId account, long sessionId)
    {
        return RunFor(connection, RemoveOthersSql, account, sessionId);
    }

    /// <summary>Logs the account out on all devices.</summary>
    public static void RemoveAll(SqliteConnection connection, AccountId account)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveAllSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Ends the sessions that were unused for the longest time, if there are too many.</summary>
    public static void RemoveOldest(SqliteConnection connection, AccountId account, int most)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveOldestSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$most", most);
        command.ExecuteNonQuery();
    }

    /// <returns>How many sessions were deleted.</returns>
    public static int RemoveUnusedSince(SqliteConnection connection, long earliestUse)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveUnusedSql;
        command.Parameters.AddWithValue("$earliestUse", earliestUse);
        return command.ExecuteNonQuery();
    }

    private static int RunFor(SqliteConnection connection, string sql, AccountId account, long sessionId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$sessionId", sessionId);
        return command.ExecuteNonQuery();
    }
}
