namespace Tavrn.Node.Tests.Files;

/// <summary>A file whose first transfer breaks off in the middle.</summary>
internal sealed class BreakingStream : MemoryStream
{
    private readonly long _breakAt;
    private readonly Func<bool> _canBreak;
    private bool _hasBroken;

    /// <param name="content">The whole file.</param>
    /// <param name="breakAt">After how many bytes it breaks.</param>
    /// <param name="canBreak">Waits for this before, because data that is still on its way gets lost.</param>
    public BreakingStream(byte[] content, long breakAt, Func<bool> canBreak)
        : base(content)
    {
        _canBreak = canBreak;
        _breakAt = breakAt;
    }

    /// <summary>Where the last transfer began.</summary>
    public long LastStart { get; private set; }

    public override long Position
    {
        get => base.Position;
        set
        {
            LastStart = value;
            base.Position = value;
        }
    }

    public override long Seek(long offset, SeekOrigin loc)
    {
        LastStart = base.Seek(offset, loc);
        return LastStart;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!_hasBroken && base.Position >= _breakAt)
        {
            while (!_canBreak())
            {
                await Task.Delay(10, cancellationToken);
            }

            _hasBroken = true;
            throw new IOException("The connection broke.");
        }

        return await base.ReadAsync(buffer, cancellationToken);
    }
}
