using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Reports;

/// <summary>SQL for the reports of members. Those of the public form are in <see cref="PublicReportStore"/>.</summary>
internal static class ReportStore
{
    private const string AddSql = """
        INSERT INTO reports (
            server_number, channel_id, message_id, reporter_id, reason, reported_at, visible_to_node_at)
        VALUES ($server, $channel, $message, $reporter, $reason, $now, $visibleToNodeAt)
        """;

    private const string HasReportedSql = """
        SELECT EXISTS (
            SELECT 1 FROM reports
            WHERE reporter_id = $reporter AND server_number = $server AND message_id IS $message)
        """;

    private const string CountOfReporterSql = """
        SELECT COUNT(*) FROM reports WHERE reporter_id = $reporter AND server_number = $server
        """;

    private const string Columns = """
        SELECT report_id, server_number, channel_id, message_id, reporter_id, reason, reported_at FROM reports
        """;

    private const string FindSql = $"{Columns} WHERE report_id = $report AND server_number = $server";

    // Without a message, only Node Admins see it, because it is about the Server itself.
    private const string ListSql = $"""
        {Columns} WHERE server_number = $server AND report_id > $after AND message_id IS NOT NULL
        ORDER BY report_id LIMIT $most
        """;

    private const string RemoveSql = "DELETE FROM reports WHERE report_id = $report AND server_number = $server";

    private const string RemoveOfReporterSql = "DELETE FROM reports WHERE reporter_id = $reporter";

    /// <summary>Saves a report.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="server">Where it happened.</param>
    /// <param name="report">The report. Its ID is not used.</param>
    /// <param name="visibleToNodeAt">From when on Node Admins see it as well.</param>
    public static void Add(SqliteConnection connection, ServerNumber server, ReportRow report, long visibleToNodeAt)
    {
        connection.Run(
            AddSql,
            ("$server", server.Value),
            ("$channel", report.Channel),
            ("$message", report.Message),
            ("$reporter", report.Reporter!.Value.Value),
            ("$reason", report.Reason),
            ("$now", report.ReportedAt),
            ("$visibleToNodeAt", visibleToNodeAt));
    }

    /// <summary>Tells whether someone waits for an answer to the same report.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="server">Where it happened.</param>
    /// <param name="reporter">Who reports it.</param>
    /// <param name="message">The message, or nothing for the Server itself.</param>
    public static bool HasReported(
        SqliteConnection connection,
        ServerNumber server,
        AccountId reporter,
        long? message)
    {
        return connection.ReadAnswer(
            HasReportedSql,
            ("$server", server.Value),
            ("$reporter", reporter.Value),
            ("$message", message));
    }

    public static long CountOf(SqliteConnection connection, ServerNumber server, AccountId reporter)
    {
        return (long)connection.ReadValue(
            CountOfReporterSql,
            ("$server", server.Value),
            ("$reporter", reporter.Value))!;
    }

    public static ReportRow? Find(SqliteConnection connection, ServerNumber server, long report)
    {
        return connection.ReadFirst(FindSql, Read, ("$report", report), ("$server", server.Value));
    }

    /// <summary>Lists the reports about messages on a Server, the oldest first.</summary>
    public static List<ReportRow> List(SqliteConnection connection, ServerNumber server, long after, int most)
    {
        return connection.ReadAll(ListSql, Read, ("$server", server.Value), ("$after", after), ("$most", most));
    }

    public static void Remove(SqliteConnection connection, ServerNumber server, long report)
    {
        connection.Run(RemoveSql, ("$report", report), ("$server", server.Value));
    }

    /// <summary>Forgets the reports of an account that is deleted for good.</summary>
    public static void RemoveOf(SqliteConnection connection, AccountId reporter)
    {
        connection.Run(RemoveOfReporterSql, ("$reporter", reporter.Value));
    }

    private static ReportRow Read(SqliteDataReader reader)
    {
        return new ReportRow(
            reader.GetInt64(0),
            reader.GetValue(1) is long server ? new ServerNumber(server) : null,
            reader.GetValue(2) as long?,
            reader.GetValue(3) as long?,
            reader.GetValue(4) is long reporter ? new AccountId(reporter) : null,
            reader.GetString(5),
            reader.GetInt64(6));
    }
}
