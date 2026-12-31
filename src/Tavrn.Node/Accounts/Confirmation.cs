namespace Tavrn.Node.Accounts;

/// <summary>Whether a change was confirmed with the second factor, and therefore made.</summary>
/// <param name="IsConfirmed">False if the code was wrong, or was not checked because of the waiting time.</param>
/// <param name="Wait">How long to wait before the next try, after too many wrong codes. Otherwise zero.</param>
internal sealed record Confirmation(bool IsConfirmed, TimeSpan Wait);
