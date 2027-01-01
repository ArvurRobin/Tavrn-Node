namespace Tavrn.Node.Reports;

/// <summary>A report that Node Admins can decide.</summary>
/// <param name="Report">What every report has.</param>
/// <param name="Form">Only if it came through the public form.</param>
internal sealed record NodeReportRow(ReportRow Report, PublicReport? Form);
