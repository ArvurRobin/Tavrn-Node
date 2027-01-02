using Tavrn.Node.Accounts;

namespace Tavrn.Node.Files;

/// <summary>
/// Knows which uploads are running. An app whose connection broke comes back before the Node notices the break, so the
/// new connection takes over from the old one.
/// </summary>
internal sealed class RunningUploads
{
    // A message has up to nine files. Everything above would only be slower.
    private const int MostPerAccount = 10;

    // Each needs about 200 KB of memory, most of it for the encrypted connection.
    private const int MostAtOnce = 100;

    private readonly Lock _lock = new();
    private readonly Dictionary<long, RunningUpload> _running = [];

    /// <summary>Begins to receive an upload. Whoever gets it disposes it at the end.</summary>
    /// <returns>Nothing if too many are running.</returns>
    public async Task<RunningUpload?> TryBeginAsync(
        AccountId account,
        long upload,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            RunningUpload? former;
            lock (_lock)
            {
                if (!_running.TryGetValue(upload, out former))
                {
                    if (_running.Count >= MostAtOnce
                        || _running.Values.Count(one => one.Account == account) >= MostPerAccount)
                    {
                        return null;
                    }

                    var running = new RunningUpload(this, account, upload);
                    _running.Add(upload, running);
                    return running;
                }
            }

            await former.StopAsync(cancellationToken);
        }
    }

    public bool IsRunning(long upload)
    {
        lock (_lock)
        {
            return _running.ContainsKey(upload);
        }
    }

    /// <summary>Only for <see cref="RunningUpload"/>.</summary>
    internal void Remove(RunningUpload upload)
    {
        lock (_lock)
        {
            _running.Remove(upload.Upload);
        }
    }
}
