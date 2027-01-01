using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Reports;

/// <summary>A report that nobody has decided yet.</summary>
/// <param name="Id">Names the report.</param>
/// <param name="Server">Where it happened, or nothing if it came through the public form.</param>
/// <param name="Channel">The channel of the message, or nothing if the Server itself was reported.</param>
/// <param name="Message">The message, or nothing if the Server itself was reported.</param>
/// <param name="Reporter">Who has reported it, or nothing if it came through the public form.</param>
/// <param name="Reason">What the reporter has written.</param>
/// <param name="ReportedAt">In milliseconds since 1970, UTC.</param>
internal sealed record ReportRow(
    long Id,
    ServerNumber? Server,
    long? Channel,
    long? Message,
    AccountId? Reporter,
    string Reason,
    long ReportedAt);
