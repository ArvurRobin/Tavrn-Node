namespace Tavrn.Node.Reports;

/// <summary>What a moderator or Node Admin has decided about a report.</summary>
/// <param name="IsUpheld">Whether the report was right.</param>
/// <param name="Place">The name of the channel, or an empty text.</param>
/// <param name="Answer">For the person who has reported it.</param>
internal sealed record ReportDecision(bool IsUpheld, string Place, string Answer);
