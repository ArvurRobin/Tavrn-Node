namespace Tavrn.Node.Administration;

/// <summary>Something that a Node Admin has done.</summary>
/// <param name="Id">The next page begins before the last ID.</param>
/// <param name="HappenedAt">Milliseconds since 1970, UTC.</param>
/// <param name="Action">What was done, see LoggedAction in action_log.proto.</param>
/// <param name="Actor">The username of today, or nothing if the account no longer exists.</param>
/// <param name="Account">Whom it concerns, if it concerns someone.</param>
/// <param name="Subject">What it concerns, for example the name of a Server.</param>
/// <param name="Reason">What the Node Admin gave as the reason.</param>
internal sealed record NodeLogEntry(
    long Id,
    long HappenedAt,
    string Action,
    string Actor,
    string Account,
    string Subject,
    string Reason);
