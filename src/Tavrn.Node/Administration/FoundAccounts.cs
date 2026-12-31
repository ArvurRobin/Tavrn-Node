using Tavrn.Node.Accounts;

namespace Tavrn.Node.Administration;

/// <summary>Accounts whose username begins with the word that a Node Admin has entered.</summary>
/// <param name="Accounts">In the order of their names.</param>
/// <param name="HasMore">Whether there are more than these.</param>
internal sealed record FoundAccounts(IReadOnlyList<AccountSummary> Accounts, bool HasMore);
