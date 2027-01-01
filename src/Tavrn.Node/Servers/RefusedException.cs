using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>
/// Ends an action that is not allowed. It is an exception because some rules can only be checked after a part of the
/// change was made, and throwing makes the database undo that part.
/// </summary>
internal sealed class RefusedException : Exception
{
    public RefusedException(ErrorCode error)
        : base($"The request was refused: {error}.")
    {
        Error = error;
    }

    /// <summary>What the app learns.</summary>
    public ErrorCode Error { get; }
}
