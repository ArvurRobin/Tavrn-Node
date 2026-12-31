namespace Tavrn.Node.Gateway;

/// <summary>
/// Limits how many requests one connection can send: some at once, and then a steady number per second. Not safe for
/// several threads, because each connection handles its requests one after the other.
/// </summary>
internal sealed class RequestLimit
{
    /// <summary>Enough for an app that loads everything after its start.</summary>
    public const int MostAtOnce = 50;

    private const int PerSecond = 20;

    private readonly TimeProvider _time;
    private double _free = MostAtOnce;
    private long _countedAt;

    public RequestLimit(TimeProvider time)
    {
        _time = time;
        _countedAt = time.GetTimestamp();
    }

    /// <summary>Counts one more request.</summary>
    /// <returns>False if there were too many. After a second, there is room again.</returns>
    public bool TryCount()
    {
        long now = _time.GetTimestamp();
        _free = Math.Min(MostAtOnce, _free + (_time.GetElapsedTime(_countedAt, now).TotalSeconds * PerSecond));
        _countedAt = now;
        if (_free < 1)
        {
            return false;
        }

        _free--;
        return true;
    }
}
