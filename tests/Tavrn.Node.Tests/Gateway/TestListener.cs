using Tavrn.Client;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>Keeps everything that a real client hears, for the tests to read.</summary>
internal sealed class TestListener : INodeListener
{
    public Inbox<NodeHello> Hellos { get; } = new();

    public Inbox<Event> Events { get; } = new();

    public Inbox<NodeSignal> Signals { get; } = new();

    public Task OnConnectedAsync(NodeHello hello)
    {
        Hellos.Add(hello);
        return Task.CompletedTask;
    }

    public Task OnEventAsync(Event change)
    {
        // Logins of the test itself also cause events, which are not what the tests are about.
        if (change.SessionsChanged is null)
        {
            Events.Add(change);
        }

        return Task.CompletedTask;
    }

    public Task OnSignalAsync(NodeSignal signal)
    {
        Signals.Add(signal);
        return Task.CompletedTask;
    }

    public Task OnDisconnectedAsync()
    {
        return Task.CompletedTask;
    }
}
