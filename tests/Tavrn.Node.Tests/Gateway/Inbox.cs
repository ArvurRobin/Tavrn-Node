using System.Threading.Channels;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>Lets a test wait for the next thing that a listener hears.</summary>
internal sealed class Inbox<T>
{
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(20);

    private readonly Channel<T> _items = Channel.CreateUnbounded<T>();

    public void Add(T item)
    {
        _items.Writer.TryWrite(item);
    }

    public Task<T> ReceiveAsync(CancellationToken cancellationToken)
    {
        return _items.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(s_patience, cancellationToken);
    }
}
