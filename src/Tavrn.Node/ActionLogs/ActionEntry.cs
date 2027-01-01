using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.ActionLogs;

/// <summary>Something that a person with special rights has done.</summary>
/// <param name="Action">What was done.</param>
/// <param name="Actor">Who did it.</param>
/// <param name="IsByNodeAdmin">Whether the person did it as a Node Admin, and not as a member of the Server.</param>
/// <param name="Account">Whom it concerns, if it concerns someone.</param>
/// <param name="Subject">
/// The name of the channel, role or other thing. Never the name of an account, because that has to disappear together
/// with the account.
/// </param>
/// <param name="Reason">What the person gave as the reason.</param>
internal sealed record ActionEntry(
    LoggedAction Action,
    AccountId Actor,
    bool IsByNodeAdmin = false,
    AccountId? Account = null,
    string Subject = "",
    string Reason = "");
