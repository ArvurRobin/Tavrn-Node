namespace Tavrn.Node.Chat;

/// <summary>
/// Limits how often something happens for each of many keys. It only remembers one moment for each key: when everything
/// that was counted so far is used up at the steady speed. A moment in the past means the same as no entry, so keys
/// that are quiet cost no memory.
/// </summary>
internal sealed class RateLimit<TKey>
    where TKey : struct
{
    private const int FirstCleanUp = 1024;

    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly Dictionary<TKey, long> _usedUpAt = [];
    private int _nextCleanUp = FirstCleanUp;

    public RateLimit(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>Counts once more for this key.</summary>
    /// <param name="key">For whom.</param>
    /// <param name="mostAtOnce">How often it can happen without a pause.</param>
    /// <param name="perSecond">How often it can happen per second after that.</param>
    /// <returns>How long to wait until there is room again, or zero if it was counted.</returns>
    public TimeSpan Count(TKey key, long mostAtOnce, long perSecond)
    {
        long now = _time.GetTimestamp();
        long pause = _time.TimestampFrequency / perSecond;
        lock (_lock)
        {
            long usedUpAt = Math.Max(now, _usedUpAt.GetValueOrDefault(key)) + pause;
            long tooFar = usedUpAt - now - (mostAtOnce * pause);
            if (tooFar > 0)
            {
                return _time.GetElapsedTime(0, tooFar);
            }

            _usedUpAt[key] = usedUpAt;
            ForgetQuietOnes(now);
            return TimeSpan.Zero;
        }
    }

    private void ForgetQuietOnes(long now)
    {
        if (_usedUpAt.Count < _nextCleanUp)
        {
            return;
        }

        foreach ((TKey key, long usedUpAt) in _usedUpAt)
        {
            if (usedUpAt <= now)
            {
                _usedUpAt.Remove(key);
            }
        }

        // Only looks again once there are twice as many, so that this never happens with every message.
        _nextCleanUp = Math.Max(FirstCleanUp, _usedUpAt.Count * 2);
    }
}
