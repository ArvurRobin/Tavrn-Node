using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Node.Tests.Backups;
using Tavrn.Node.Updates;
using Tavrn.Testing;

namespace Tavrn.Node.Tests.Updates;

/// <summary>A Node of version 1.0.0 that looks for new versions on a web server of the test.</summary>
internal sealed class TestUpdates : IAsyncDisposable
{
    private TestReleaseServer? _server;

    public TestBackups Node { get; } = new();

    public TestReleases Releases { get; } = new();

    public TestLifetime Lifetime { get; } = new();

    public TestReleaseServer Server => _server!;

    public NodeUpdates Updates { get; private set; } = null!;

    public async Task OpenAsync(bool hasStarter = true)
    {
        await Node.OpenAsync();
        _server = new TestReleaseServer(Releases.Folder);
        await _server.StartAsync();
        Updates = new NodeUpdates(
            new UpdateOptions(_server.Address, Releases.Trust, new Version(1, 0, 0), hasStarter),
            Node.DataFolder,
            Node.Backups,
            Lifetime,
            Node.Accounts.Clock,
            NullLogger<NodeUpdates>.Instance);
    }

    public async ValueTask DisposeAsync()
    {
        Updates?.Dispose();
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        Lifetime.Dispose();
        Releases.Dispose();
        await Node.DisposeAsync();
    }
}
