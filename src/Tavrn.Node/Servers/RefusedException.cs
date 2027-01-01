using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>
/// Ends an action that is not allowed. It is an exception because some rules can only be checked after a part of the
/// change was made, and throwing makes the database undo that part.
/// </summary>
internal sealed class RefusedException : Exception
{
    /// <param name="error">What the app learns.</param>
    /// <param name="wait">How long the app has to wait before it can try again, if that helps.</param>
    public RefusedException(ErrorCode error, TimeSpan wait = default)
        : base($"The request was refused: {error}.")
    {
        Error = error;
        Wait = wait;
    }

    public ErrorCode Error { get; }

    public TimeSpan Wait { get; }

    /// <summary>Turns the refusal into the reply that the app gets.</summary>
    public Reply ToReply()
    {
        return new Reply { Error = Error, WaitSeconds = (uint)Math.Ceiling(Wait.TotalSeconds) };
    }
}
