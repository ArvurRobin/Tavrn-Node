namespace Tavrn.Node.Files;

/// <summary>What came out of sending a part of an upload.</summary>
/// <param name="Offset">How many bytes the Node has now.</param>
/// <param name="IsConflict">True if the part did not begin there. Nothing was taken then.</param>
internal readonly record struct ReceivedPart(long Offset, bool IsConflict = false);
