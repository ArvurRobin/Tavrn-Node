namespace Tavrn.Node.Administration;

/// <summary>What is left to do after a decision.</summary>
/// <param name="UnreachedEmail">
/// The address of a reporter whom the Node could not tell the decision, so that the Node Admin can do it. The Node has
/// already forgotten it.
/// </param>
internal sealed record DecidedReport(string? UnreachedEmail);
