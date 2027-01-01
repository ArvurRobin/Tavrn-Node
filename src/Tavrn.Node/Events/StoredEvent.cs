using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Events;

/// <summary>An entry of the event log.</summary>
/// <param name="Id">Rises with each event of the Node.</param>
/// <param name="Kind">What has changed.</param>
/// <param name="Account">Whose devices learn about it. Nothing stands for all members of the Server.</param>
/// <param name="Server">Where it happened, or nothing if it is about the account.</param>
/// <param name="Item">Which part of the Server it is about. The kind defines the meaning.</param>
internal sealed record StoredEvent(
    long Id,
    EventKind Kind,
    AccountId? Account,
    ServerNumber? Server = null,
    long? Item = null);
