using System.Net.WebSockets;
using Google.Protobuf;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>
/// An app that sends and receives single messages, so that a test can also do what no real app would.
/// </summary>
internal sealed class TestApp
{
    private readonly WebSocket _socket;
    private readonly ByteString _logId;

    public TestApp(WebSocket socket, ByteString logId, Task nodeSide)
    {
        _socket = socket;
        _logId = logId;
        NodeSide = nodeSide;
    }

    /// <summary>Ends when the Node has finished with this connection.</summary>
    public Task NodeSide { get; }

    public async Task<NodeHello> SayHelloAsync(CancellationToken cancellationToken, long? lastEventId = null)
    {
        var hello = new AppHello
        {
            ProtocolVersion = ProtocolVersion.Current,
            OldestProtocolVersion = ProtocolVersion.OldestSupported,
            SeenEvents = lastEventId is long id ? new SeenEvents { LogId = _logId, LastEventId = (ulong)id } : null,
        };
        await SendAsync(new AppMessage { Hello = hello }, cancellationToken);
        return (await ReceiveAsync(cancellationToken)).Hello;
    }

    public Task SendAsync(AppMessage message, CancellationToken cancellationToken)
    {
        return SendAsync(message.ToByteArray(), WebSocketMessageType.Binary, cancellationToken);
    }

    public async Task SendAsync(byte[] bytes, WebSocketMessageType type, CancellationToken cancellationToken)
    {
        await _socket.SendAsync(bytes, type, endOfMessage: true, cancellationToken);
    }

    public async Task<Reply> AskAsync(Request request, CancellationToken cancellationToken)
    {
        await SendAsync(new AppMessage { Request = request }, cancellationToken);
        return (await ReceiveAsync(cancellationToken)).Reply;
    }

    public async Task<NodeMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ReceiveResult<NodeMessage> result = await MessageReceiver.ReceiveAsync(
            _socket,
            NodeMessage.Parser,
            ConnectionRules.LargestNodeMessageBytes,
            cancellationToken);
        Assert.Equal(ReceiveOutcome.Received, result.Outcome);
        return result.Message!;
    }

    /// <summary>Reads until the goodbye, closes the own side and waits until the Node has finished.</summary>
    public async Task<GoodbyeReason> ReceiveGoodbyeAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            NodeMessage message = await ReceiveAsync(cancellationToken);
            if (message.Goodbye is Goodbye goodbye)
            {
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, cancellationToken);
                await NodeSide.WaitAsync(cancellationToken);
                return goodbye.Reason;
            }
        }
    }

    public void Abort()
    {
        _socket.Abort();
    }
}
