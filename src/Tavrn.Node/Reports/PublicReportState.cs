namespace Tavrn.Node.Reports;

/// <summary>What the public form needs to know before it asks for anything.</summary>
/// <param name="IsOpen">Whether people without an account can report something on this Node.</param>
internal sealed record PublicReportState(bool IsOpen);
