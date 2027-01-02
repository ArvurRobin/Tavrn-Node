namespace Tavrn.Node.Backups;

/// <summary>An entry in the list of deletions. <see cref="DeletionKind"/> says what the parts mean.</summary>
/// <param name="Id">Rises with every entry.</param>
/// <param name="Kind">What was deleted.</param>
/// <param name="Server">The number of the Server.</param>
/// <param name="Item">The channel, thread, message or whatever else it was.</param>
/// <param name="Account">The number of the account.</param>
/// <param name="HappenedAt">In milliseconds since 1970, UTC.</param>
/// <param name="Flag">Depends on the kind.</param>
/// <param name="NotedAt">When the entry was added.</param>
internal sealed record Deletion(
    long Id,
    DeletionKind Kind,
    long? Server,
    long? Item,
    long? Account,
    long? HappenedAt,
    bool Flag,
    long NotedAt);
