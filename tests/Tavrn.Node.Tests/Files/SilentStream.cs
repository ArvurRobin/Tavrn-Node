namespace Tavrn.Node.Tests.Files;

/// <summary>A connection that sends something, and then nothing more without ending.</summary>
internal sealed class SilentStream : MemoryStream
{
    private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SilentStream(ReadOnlyMemory<byte> content)
        : base(content.ToArray())
    {
    }

    /// <summary>Ends when everything was read, and someone asks for more.</summary>
    public Task WhenWaiting => _waiting.Task;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int length = await base.ReadAsync(buffer, cancellationToken);
        if (length == 0)
        {
            _waiting.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return length;
    }
}
