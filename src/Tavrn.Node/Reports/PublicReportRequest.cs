namespace Tavrn.Node.Reports;

/// <summary>What someone without an account sends with the public form.</summary>
/// <param name="Place">Where the content is, such as the name of the Server and the channel.</param>
/// <param name="Reason">Why it is illegal.</param>
/// <param name="Name">Can be empty.</param>
/// <param name="Email">For the confirmation and the decision. Can be empty.</param>
/// <param name="IsHonest">Whether the person states that everything is correct as far as they know.</param>
internal sealed record PublicReportRequest(string Place, string Reason, string Name, string Email, bool IsHonest);
