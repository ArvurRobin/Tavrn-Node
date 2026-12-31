using Tavrn.Node.Accounts;

namespace Tavrn.Node.Events;

/// <summary>An entry of the event log.</summary>
/// <param name="Id">Rises with each event of the Node.</param>
/// <param name="Kind">What has changed.</param>
/// <param name="Account">Whose devices learn about it.</param>
internal sealed record StoredEvent(long Id, EventKind Kind, AccountId Account);
