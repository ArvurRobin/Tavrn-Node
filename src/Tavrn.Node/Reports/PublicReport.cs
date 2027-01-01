namespace Tavrn.Node.Reports;

/// <summary>A report of someone without an account.</summary>
/// <param name="Place">Where the content is, in the words of the person.</param>
/// <param name="Reason">Why it is illegal.</param>
/// <param name="Name">Can be empty.</param>
/// <param name="Email">Can be empty.</param>
/// <param name="ReportedAt">In milliseconds since 1970, UTC.</param>
internal sealed record PublicReport(string Place, string Reason, string Name, string Email, long ReportedAt)
{
    /// <summary>Hides who has reported what.</summary>
    public override string ToString()
    {
        return "hidden";
    }
}
