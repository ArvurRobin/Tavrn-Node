using Microsoft.Extensions.Hosting;

namespace Tavrn.Node.Tests.Updates;

/// <summary>Notices when a part of the Node wants to end it.</summary>
internal sealed class TestLifetime : IHostApplicationLifetime, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();

    public CancellationToken ApplicationStarted => CancellationToken.None;

    public CancellationToken ApplicationStopping => _stopping.Token;

    public CancellationToken ApplicationStopped => CancellationToken.None;

    public void StopApplication()
    {
        _stopping.Cancel();
    }

    public void Dispose()
    {
        _stopping.Dispose();
    }
}
