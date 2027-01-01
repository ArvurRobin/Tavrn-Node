using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Reports;

/// <summary>
/// Tells people what was decided about them or about their reports, also if they are offline at that moment. This is
/// also the only place with the SQL for it.
/// </summary>
internal static class Notices
{
    /// <summary>How long someone can complain about a decision, and has to be able to read it.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(183);

    private const int MostListed = 200;

    private const string AddSql = """
        INSERT INTO notices (account_id, kind, created_at, server_number, place, text)
        VALUES ($account, $kind, $now, $server, $place, $text)
        """;

    private const string ListSql = """
        SELECT notice_id, kind, notices.created_at, server_id, place, text
        FROM notices LEFT JOIN servers USING (server_number)
        WHERE account_id = $account ORDER BY notice_id DESC LIMIT $most
        """;

    private const string RemoveSql = "DELETE FROM notices WHERE account_id = $account AND notice_id = $notice";
    private const string RemoveAllSql = "DELETE FROM notices WHERE account_id = $account";
    private const string RemoveOldSql = "DELETE FROM notices WHERE created_at <= $latest";

    /// <summary>Must happen within the same change as the decision.</summary>
    public static void Add(SqliteConnection connection, AccountId account, NewNotice notice, long now)
    {
        connection.Run(
            AddSql,
            ("$account", account.Value),
            ("$kind", (long)notice.Kind),
            ("$now", now),
            ("$server", notice.Server?.Value),
            ("$place", notice.Place),
            ("$text", notice.Text));
        EventLog.Add(connection, EventKind.NoticesChanged, account);
    }

    /// <summary>Lists the notices of an account, the newest first.</summary>
    public static List<Notice> List(SqliteConnection connection, AccountId account)
    {
        return connection.ReadAll(
            ListSql,
            reader => new Notice
            {
                NoticeId = (ulong)reader.GetInt64(0),
                Kind = (NoticeKind)reader.GetInt64(1),
                CreatedAtMs = (ulong)reader.GetInt64(2),
                ServerId = reader.GetValue(3) is byte[] server ? ByteString.CopyFrom(server) : ByteString.Empty,
                Place = reader.GetString(4),
                Text = reader.GetString(5),
            },
            ("$account", account.Value),
            ("$most", MostListed));
    }

    /// <summary>Deletes a notice, if the account has such a one.</summary>
    public static bool Dismiss(SqliteConnection connection, AccountId account, long notice)
    {
        bool hasExisted = connection.Run(RemoveSql, ("$account", account.Value), ("$notice", notice)) == 1;
        if (hasExisted)
        {
            EventLog.Add(connection, EventKind.NoticesChanged, account);
        }

        return hasExisted;
    }

    public static void RemoveAll(SqliteConnection connection, AccountId account)
    {
        connection.Run(RemoveAllSql, ("$account", account.Value));
    }

    /// <returns>How many notices were deleted.</returns>
    public static int RemoveOld(SqliteConnection connection, DateTimeOffset now)
    {
        return connection.Run(RemoveOldSql, ("$latest", (now - Lifetime).ToUnixTimeMilliseconds()));
    }
}
