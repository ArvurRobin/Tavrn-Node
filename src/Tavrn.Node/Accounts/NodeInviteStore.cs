using Microsoft.Data.Sqlite;

namespace Tavrn.Node.Accounts;

/// <summary>The only place with SQL for the invitations to the Node.</summary>
internal static class NodeInviteStore
{
    private const string AddSql = """
        INSERT INTO node_invites (code_hash, username, email, expires_at)
        VALUES ($codeHash, $username, $email, $expiresAt)
        """;

    private const string FindSql = """
        SELECT username FROM node_invites WHERE code_hash = $codeHash AND expires_at > $now
        """;

    private const string IsReservedSql = """
        SELECT EXISTS (SELECT 1 FROM node_invites WHERE username = $username AND expires_at > $now)
        """;

    private const string RemoveSql = "DELETE FROM node_invites WHERE code_hash = $codeHash";
    private const string ListSql = """
        SELECT code_hash, username, email, expires_at FROM node_invites
        WHERE expires_at > $now ORDER BY expires_at LIMIT $most
        """;

    private const string RemoveExpiredSql = "DELETE FROM node_invites WHERE expires_at <= $now";

    public static void Add(
        SqliteConnection connection,
        byte[] codeHash,
        string? username,
        string? email,
        long expiresAt)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = AddSql;
        command.Parameters.AddWithValue("$codeHash", codeHash);
        command.Parameters.AddWithValue("$username", (object?)username ?? DBNull.Value);
        command.Parameters.AddWithValue("$email", (object?)email ?? DBNull.Value);
        command.Parameters.AddWithValue("$expiresAt", expiresAt);
        command.ExecuteNonQuery();
    }

    /// <summary>Returns the invitation, or nothing if there is none or it has expired.</summary>
    public static NodeInvite? Find(SqliteConnection connection, byte[] codeHash, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = FindSql;
        command.Parameters.AddWithValue("$codeHash", codeHash);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteScalar() switch
        {
            null => null,
            string username => new NodeInvite(username),
            _ => new NodeInvite(Username: null),
        };
    }

    /// <summary>Tells whether a Node Admin keeps this username for someone.</summary>
    public static bool IsReserved(SqliteConnection connection, string username, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = IsReservedSql;
        command.Parameters.AddWithValue("$username", username);
        command.Parameters.AddWithValue("$now", now);
        return (long)command.ExecuteScalar()! == 1;
    }

    /// <summary>Lists the invitations nobody has used yet, the oldest first.</summary>
    public static List<OpenInvite> List(SqliteConnection connection, long now, int most)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ListSql;
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$most", most);
        using SqliteDataReader reader = command.ExecuteReader();
        var invites = new List<OpenInvite>();
        while (reader.Read())
        {
            string? username = reader.IsDBNull(1) ? null : reader.GetString(1);
            string? email = reader.IsDBNull(2) ? null : reader.GetString(2);
            invites.Add(new OpenInvite(reader.GetFieldValue<byte[]>(0), username, email, reader.GetInt64(3)));
        }

        return invites;
    }

    /// <returns>False if there is no such invitation.</returns>
    public static bool Remove(SqliteConnection connection, byte[] codeHash)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveSql;
        command.Parameters.AddWithValue("$codeHash", codeHash);
        return command.ExecuteNonQuery() == 1;
    }

    /// <returns>How many invitations were deleted.</returns>
    public static int RemoveExpired(SqliteConnection connection, long now)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = RemoveExpiredSql;
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteNonQuery();
    }
}
