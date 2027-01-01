namespace Tavrn.Node.Reports;

/// <summary>Answer to every refused request.</summary>
internal sealed record PublicReportRefusal(PublicReportError Error);
