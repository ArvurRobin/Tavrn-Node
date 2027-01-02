using Tavrn.Node.Accounts;

namespace Tavrn.Node.Files;

/// <summary>A connection that is sending the content of an upload at the moment.</summary>
internal sealed class RunningUpload : IDisposable
{
    private readonly RunningUploads _all;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public RunningUpload(RunningUploads all, AccountId account, long upload)
    {
        _all = all;
        Account = account;
        Upload = upload;
    }

    public AccountId Account { get; }

    public long Upload { get; }

    /// <summary>Cancelled when the same upload continues on another connection.</summary>
    public CancellationToken Stopped => _stop.Token;

    /// <summary>Ends it, and waits until nothing writes into the file any more.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stop.CancelAsync();
        await _ended.Task.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        // The source is never disposed, because another connection may be cancelling it in this moment. It holds
        // nothing but memory.
        _all.Remove(this);
        _ended.SetResult();
    }
}
