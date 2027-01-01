namespace Tavrn.Node;

/// <summary>
/// Keeps everybody out while a new version shows that it works. If it does not, the Node returns to the old version and
/// the old database, and nothing that anybody did meanwhile may get lost.
/// </summary>
internal sealed class NodeDoor
{
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public NodeDoor(bool isOpen)
    {
        if (isOpen)
        {
            Open();
        }
    }

    public bool IsOpen => _opened.Task.IsCompleted;

    public void Open()
    {
        _opened.TrySetResult();
    }

    /// <summary>Waits until the Node is in use. Everything that changes something by itself waits here first.</summary>
    public Task WhenOpenAsync(CancellationToken cancellationToken)
    {
        return _opened.Task.WaitAsync(cancellationToken);
    }
}
