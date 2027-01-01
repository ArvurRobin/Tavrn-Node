namespace Tavrn.Node.Reports;

/// <summary>What the public form shows after a report has arrived.</summary>
/// <param name="IsConfirmedByEmail">Whether the confirmation was also sent by email.</param>
internal sealed record PublicReportResult(bool IsConfirmedByEmail);
