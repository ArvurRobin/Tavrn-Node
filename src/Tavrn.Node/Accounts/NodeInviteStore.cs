using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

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
        connection.Run(
            AddSql,
            ("$codeHash", codeHash),
            ("$username", username),
            ("$email", email),
            ("$expiresAt", expiresAt));
    }

    /// <summary>Returns the invitation, or nothing if there is none or it has expired.</summary>
    public static NodeInvite? Find(SqliteConnection connection, byte[] codeHash, long now)
    {
        return connection.ReadFirst(
            FindSql,
            reader => new NodeInvite(reader.GetValue(0) as string),
            ("$codeHash", codeHash),
            ("$now", now));
    }

    /// <summary>Tells whether a Node Admin keeps this username for someone.</summary>
    public static bool IsReserved(SqliteConnection connection, string username, long now)
    {
        return connection.ReadAnswer(IsReservedSql, ("$username", username), ("$now", now));
    }

    /// <summary>Lists the invitations nobody has used yet, the oldest first.</summary>
    public static List<OpenInvite> List(SqliteConnection connection, long now, int most)
    {
        return connection.ReadAll(ListSql, ReadInvite, ("$now", now), ("$most", most));
    }

    /// <returns>False if there is no such invitation.</returns>
    public static bool Remove(SqliteConnection connection, byte[] codeHash)
    {
        return connection.Run(RemoveSql, ("$codeHash", codeHash)) == 1;
    }

    /// <returns>How many invitations were deleted.</returns>
    public static int RemoveExpired(SqliteConnection connection, long now)
    {
        return connection.Run(RemoveExpiredSql, ("$now", now));
    }

    private static OpenInvite ReadInvite(SqliteDataReader reader)
    {
        return new OpenInvite(
            reader.GetFieldValue<byte[]>(0),
            reader.GetValue(1) as string,
            reader.GetValue(2) as string,
            reader.GetInt64(3));
    }
}
