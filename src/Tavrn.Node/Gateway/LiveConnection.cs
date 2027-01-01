using System.Net.WebSockets;
using System.Threading.Channels;
using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Channel = System.Threading.Channels.Channel;

namespace Tavrn.Node.Gateway;

/// <summary>
/// The live connection of one device. Whatever is sent waits in a short queue, so a slow device never holds up the
/// others.
/// </summary>
internal sealed class LiveConnection
{
    /// <summary>How often apps give a sign of life. Shorter pauses would cost phones more battery.</summary>
    public static readonly TimeSpan PauseBetweenSignsOfLife = TimeSpan.FromSeconds(30);

    /// <summary>
    /// A device that reads too slowly is disconnected when this many messages wait. It is several times what
    /// <see cref="EventFeed"/> hands out at once, so that a quick device survives a sudden rush.
    /// </summary>
    public const int MostWaiting = 1024;

    /// <summary>
    /// A device gets no further answers while more than this waits for it. Without this, one that asks for page after
    /// page and never reads them could fill the memory of the Node.
    /// </summary>
    public const int MostWaitingBytes = 256 * 1024;

    // Long enough for a phone with a bad connection to miss two signs of life.
    private static readonly TimeSpan s_longestSilence = PauseBetweenSignsOfLife * 3;
    private static readonly TimeSpan s_timeForHello = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_timeForGoodbye = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_pauseForSlowDevice = TimeSpan.FromMilliseconds(50);

    private readonly WebSocket _socket;
    private readonly TimeProvider _time;
    private readonly RequestLimit _requests;

    // Empty while the connection is idle, so it needs nearly no memory then.
    private readonly Channel<byte[]> _waiting = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(MostWaiting) { SingleReader = true });

    private int _waitingBytes;
    private long _patienceStartedAt;
    private TimeSpan _patience = s_timeForHello;
    private volatile bool _isSending;
    private volatile bool _isEnding;

    public LiveConnection(WebSocket socket, Session session, TimeProvider time)
    {
        _socket = socket;
        _time = time;
        _requests = new RequestLimit(time);
        _patienceStartedAt = time.GetTimestamp();
        Session = session;
        SessionCheckedAt = time.GetUtcNow();
    }

    /// <summary>Who is connected, as of the start of the connection.</summary>
    public Session Session { get; }

    /// <summary>When the session was last marked as used. Only used by <see cref="LiveConnectionCare"/>.</summary>
    public DateTimeOffset SessionCheckedAt { get; set; }

    /// <summary>
    /// Whether the connection gets the events of its account. Only used by <see cref="LiveConnections"/>, under its
    /// lock.
    /// </summary>
    public bool FollowsEvents { get; set; }

    /// <summary>True once the Node has said goodbye. Requests are no longer answered then.</summary>
    public bool IsEnding => _isEnding;

    /// <summary>Waits for the next message of the app.</summary>
    /// <exception cref="WebSocketException">The connection is lost.</exception>
    public async ValueTask<ReceiveResult<AppMessage>> ReceiveAsync(CancellationToken cancellationToken)
    {
        ReceiveResult<AppMessage> result = await MessageReceiver.ReceiveAsync(
            _socket,
            AppMessage.Parser,
            ConnectionRules.LargestAppMessageBytes,
            cancellationToken);

        // After the goodbye, further messages must not prolong the connection.
        if (!_isEnding)
        {
            GivePatience(s_longestSilence);
        }

        return result;
    }

    /// <summary>
    /// Waits until the app has closed its side after a goodbye, and ignores everything else it sends.
    /// </summary>
    /// <exception cref="WebSocketException">The connection is lost.</exception>
    public async Task WaitForCloseAsync(CancellationToken cancellationToken)
    {
        // Without this, the system could throw away the goodbye that the app has not read yet.
        byte[] ignored = new byte[1024];
        ValueWebSocketReceiveResult part;
        do
        {
            part = await _socket.ReceiveAsync(ignored.AsMemory(), cancellationToken);
        }
        while (part.MessageType != WebSocketMessageType.Close);
    }

    /// <summary>Counts a request. See <see cref="RequestLimit"/>.</summary>
    public bool TryCountRequest()
    {
        return _requests.TryCount();
    }

    /// <summary>Queues a message. If the device is too slow for it, the connection ends.</summary>
    /// <param name="message">
    /// A finished message. An event goes to many devices as the same bytes, so nobody may change them.
    /// </param>
    public void Send(byte[] message)
    {
        // Before it is queued, because it may be sent at once.
        Interlocked.Add(ref _waitingBytes, message.Length);

        // After the goodbye, the queue accepts nothing more. That is no reason to break off before it has arrived.
        if (!_waiting.Writer.TryWrite(message) && !_isEnding)
        {
            Abort();
        }
    }

    /// <summary>Waits as long as the device is too far behind to get more answers.</summary>
    public async ValueTask WaitForSlowDeviceAsync(CancellationToken cancellationToken)
    {
        // This is rare, so looking again and again is cheaper than being ready to be told for every message.
        while (Volatile.Read(ref _waitingBytes) > MostWaitingBytes
            && !_isEnding
            && _socket.State == WebSocketState.Open)
        {
            await Task.Delay(s_pauseForSlowDevice, cancellationToken);
        }
    }

    /// <summary>Sends a message right away. Only possible before <see cref="SendWaitingAsync"/> has started.</summary>
    /// <remarks>
    /// It cannot be cancelled, because being ready for that costs more than the sending itself. That is no loss: when
    /// a connection ends, whatever is being sent ends with it.
    /// </remarks>
    public ValueTask SendNowAsync(byte[] message)
    {
        return _socket.SendAsync(
            message.AsMemory(),
            WebSocketMessageType.Binary,
            endOfMessage: true,
            CancellationToken.None);
    }

    /// <summary>Sends what waits in the queue and what is added later, until the connection ends.</summary>
    public async Task SendWaitingAsync(CancellationToken cancellationToken)
    {
        _isSending = true;
        try
        {
            while (await _waiting.Reader.WaitToReadAsync(cancellationToken))
            {
                while (_waiting.Reader.TryRead(out byte[]? message))
                {
                    await SendNowAsync(message);
                    Interlocked.Add(ref _waitingBytes, -message.Length);
                }
            }

            await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellationToken);
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException)
        {
            // The device is gone. This also wakes the loop that waits for its messages.
            _socket.Abort();
        }
    }

    /// <summary>
    /// Tells the app why the connection ends. Messages that already wait are still sent before. The app then has a few
    /// seconds to close its side.
    /// </summary>
    public void SayGoodbye(GoodbyeReason reason)
    {
        if (_isEnding)
        {
            return;
        }

        Send(new NodeMessage { Goodbye = new Goodbye { Reason = reason } }.ToByteArray());
        GivePatience(s_timeForGoodbye);
        _isEnding = true;
        _waiting.Writer.TryComplete();
    }

    /// <summary>Lets <see cref="SendWaitingAsync"/> end once the queue is empty.</summary>
    public void Finish()
    {
        _isEnding = true;
        _waiting.Writer.TryComplete();
    }

    /// <summary>Ends the connection if the device has been silent for too long.</summary>
    public void CheckSilence()
    {
        if (_time.GetElapsedTime(Volatile.Read(ref _patienceStartedAt)) < _patience)
        {
            return;
        }

        if (_isSending && !_isEnding)
        {
            SayGoodbye(GoodbyeReason.TooSilent);
        }
        else
        {
            Abort();
        }
    }

    /// <summary>Ends the connection at once.</summary>
    public void Abort()
    {
        _socket.Abort();
    }

    private void GivePatience(TimeSpan patience)
    {
        // The time first: the other way round, a check in between could end the connection too early.
        Volatile.Write(ref _patienceStartedAt, _time.GetTimestamp());
        _patience = patience;
    }
}
