namespace Tavrn.Node.Administration;

/// <summary>What a Node Admin has decided about a report.</summary>
/// <param name="Id">Which report.</param>
/// <param name="IsUpheld">Whether the report was right.</param>
/// <param name="Answer">For the reporter, and for the author if the message is deleted.</param>
/// <param name="DeletesMessage">Whether the reported message is deleted.</param>
internal sealed record DecideNodeReportRequest(long Id, bool IsUpheld, string Answer, bool DeletesMessage);
