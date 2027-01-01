namespace Tavrn.Node.Administration;

/// <summary>A report that Node Admins have to decide.</summary>
/// <param name="Id">Names the report.</param>
/// <param name="ReportedAt">In milliseconds since 1970, UTC.</param>
/// <param name="Reason">What the reporter has written.</param>
/// <param name="Server">The display name of the Server, or nothing if it came through the public form.</param>
/// <param name="Place">The channel, or the place as the reporter has described it. Otherwise empty.</param>
/// <param name="Reporter">The username, or the name that was entered in the public form. It can be empty.</param>
/// <param name="Email">Only from the public form. It can be empty.</param>
/// <param name="Author">Who has written the reported message, or nothing if there is none any more.</param>
/// <param name="Text">What the reported message says, or nothing if there is none any more.</param>
/// <param name="IsAboutMessage">Whether a message was reported, which may be deleted by now.</param>
internal sealed record NodeReport(
    long Id,
    long ReportedAt,
    string Reason,
    string? Server,
    string Place,
    string Reporter,
    string Email,
    string? Author,
    string? Text,
    bool IsAboutMessage);
