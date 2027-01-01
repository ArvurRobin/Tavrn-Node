using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Reports;

/// <summary>SQL for the reports that Node Admins decide: from the public form, and from Servers.</summary>
internal static class PublicReportStore
{
    private const string AddSql = """
        INSERT INTO reports (reason, reported_at, visible_to_node_at, place, contact_name, contact_email)
        SELECT $reason, $now, $now, $place, $name, $email
        WHERE (SELECT COUNT(*) FROM (SELECT 1 FROM reports WHERE server_number IS NULL LIMIT $most)) < $most
        """;

    private const string Columns = """
        SELECT report_id, server_number, channel_id, message_id, reporter_id, reason, reported_at,
            place, contact_name, contact_email
        FROM reports
        """;

    // Uses the order of the index, so the oldest ones come first.
    private const string ListForNodeSql = $"""
        {Columns} WHERE visible_to_node_at <= $now ORDER BY visible_to_node_at, report_id LIMIT $most
        """;

    private const string FindForNodeSql = $"{Columns} WHERE report_id = $report AND visible_to_node_at <= $now";

    private const string RemoveForNodeSql = "DELETE FROM reports WHERE report_id = $report";

    /// <returns>False if too many wait already.</returns>
    public static bool Add(SqliteConnection connection, PublicReport report, int most)
    {
        return connection.Run(
            AddSql,
            ("$reason", report.Reason),
            ("$now", report.ReportedAt),
            ("$place", report.Place),
            ("$name", report.Name),
            ("$email", report.Email),
            ("$most", most)) == 1;
    }

    /// <summary>Lists what Node Admins have to decide at the moment, the oldest first.</summary>
    public static List<NodeReportRow> ListForNode(SqliteConnection connection, long now, int most)
    {
        return connection.ReadAll(ListForNodeSql, Read, ("$now", now), ("$most", most));
    }

    /// <summary>Returns a report, unless it still belongs to the moderators of a Server only.</summary>
    public static NodeReportRow? FindForNode(SqliteConnection connection, long report, long now)
    {
        return connection.ReadFirst(FindForNodeSql, Read, ("$report", report), ("$now", now));
    }

    public static void RemoveForNode(SqliteConnection connection, long report)
    {
        connection.Run(RemoveForNodeSql, ("$report", report));
    }

    private static NodeReportRow Read(SqliteDataReader reader)
    {
        var report = new ReportRow(
            reader.GetInt64(0),
            reader.GetValue(1) is long server ? new ServerNumber(server) : null,
            reader.GetValue(2) as long?,
            reader.GetValue(3) as long?,
            reader.GetValue(4) is long reporter ? new AccountId(reporter) : null,
            reader.GetString(5),
            reader.GetInt64(6));
        PublicReport? form = report.Server is not null
            ? null
            : new PublicReport(
                reader.GetString(7),
                report.Reason,
                reader.GetString(8),
                reader.GetString(9),
                report.ReportedAt);
        return new NodeReportRow(report, form);
    }
}
