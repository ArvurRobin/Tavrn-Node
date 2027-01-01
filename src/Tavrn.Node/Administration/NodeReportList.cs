namespace Tavrn.Node.Administration;

/// <summary>The oldest reports that Node Admins have to decide.</summary>
/// <param name="Reports">The oldest one first.</param>
/// <param name="HasMore">Whether there are more than these.</param>
internal sealed record NodeReportList(IReadOnlyList<NodeReport> Reports, bool HasMore);
