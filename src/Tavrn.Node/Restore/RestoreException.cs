namespace Tavrn.Node.Restore;

/// <summary>
/// Ends a restore before anything has changed. The message tells the person at the console what to do.
/// </summary>
internal sealed class RestoreException(string message) : Exception(message);
