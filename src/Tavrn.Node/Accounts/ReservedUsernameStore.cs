using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>The only place with SQL for the earlier usernames of accounts.</summary>
internal static class ReservedUsernameStore
{
    private const string FindOwnerSql = """
        SELECT account_id FROM reserved_usernames WHERE username = $username AND expires_at > $now
        """;

    private const string CountSql = """
        SELECT COUNT(*) FROM reserved_usernames WHERE account_id = $id AND expires_at > $now
        """;

    private const string AddSql = """
        INSERT INTO reserved_usernames (username, account_id, expires_at) VALUES ($username, $id, $expiresAt)
        """;

    private const string RemoveSql = "DELETE FROM reserved_usernames WHERE username = $username";
    private const string RemoveAllSql = "DELETE FROM reserved_usernames WHERE account_id = $id";
    private const string RemoveExpiredSql = "DELETE FROM reserved_usernames WHERE expires_at <= $now";

    /// <summary>Returns the account that had this name, or nothing if the name is not reserved.</summary>
    public static AccountId? FindOwner(SqliteConnection connection, string username, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindOwnerSql;
        command.Parameters.AddWithValue("$username", username);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteScalar() is long id ? new AccountId(id) : null;
    }

    /// <summary>Tells how many names are reserved for this account.</summary>
    public static long Count(SqliteConnection connection, AccountId account, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = CountSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$now", now);
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Reserves a name. Expired reservations must be removed before.</summary>
    public static void Add(SqliteConnection connection, string username, AccountId account, long expiresAt)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddSql;
        command.Parameters.AddWithValue("$username", username);
        command.Parameters.AddWithValue("$id", account.Value);
        command.Parameters.AddWithValue("$expiresAt", expiresAt);
        command.ExecuteNonQuery();
    }

    /// <returns>False if the name was not reserved.</returns>
    public static bool Remove(SqliteConnection connection, string username)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveSql;
        command.Parameters.AddWithValue("$username", username);
        return command.ExecuteNonQuery() == 1;
    }

    public static void RemoveAll(SqliteConnection connection, AccountId account)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveAllSql;
        command.Parameters.AddWithValue("$id", account.Value);
        command.ExecuteNonQuery();
    }

    /// <returns>How many reservations were deleted.</returns>
    public static int RemoveExpired(SqliteConnection connection, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveExpiredSql;
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery();
    }
}
