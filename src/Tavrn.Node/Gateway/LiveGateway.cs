using System.Net.WebSockets;
using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>Accepts the live connections of apps and runs each of them from the hello to the goodbye.</summary>
internal sealed class LiveGateway
{
    private readonly LiveConnections _connections;
    private readonly CatchUp _catchUp;
    private readonly LiveRequests _requests;
    private readonly LiveSignals _signals;
    private readonly TimeProvider _time;

    public LiveGateway(
        LiveConnections connections,
        CatchUp catchUp,
        LiveRequests requests,
        LiveSignals signals,
        TimeProvider time)
    {
        _connections = connections;
        _catchUp = catchUp;
        _requests = requests;
        _signals = signals;
        _time = time;
    }

    /// <summary>Accepts a connection of someone who is logged in, and returns when it has ended.</summary>
    public async Task RunAsync(HttpContext context, Session session)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!_connections.CanAdd(session.Account))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
        await RunAsync(socket, session, context.RequestAborted);
    }

    /// <summary>Runs a WebSocket that is already open.</summary>
    internal async Task RunAsync(WebSocket socket, Session session, CancellationToken cancellationToken)
    {
        var connection = new LiveConnection(socket, session, _time);
        if (!_connections.TryAdd(connection))
        {
            // Someone else took the last place a moment ago.
            return;
        }

        try
        {
            await RunAsync(connection, cancellationToken);
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException)
        {
            // Devices lose their connection all the time.
        }
        finally
        {
            _connections.Remove(connection);
        }
    }

    private async Task RunAsync(LiveConnection connection, CancellationToken cancellationToken)
    {
        GoodbyeReason? refusal = await WelcomeAsync(connection, cancellationToken);
        if (refusal is GoodbyeReason reason)
        {
            connection.SayGoodbye(reason);
        }

        Task sending = connection.SendWaitingAsync(cancellationToken);
        try
        {
            await AnswerRequestsAsync(connection, cancellationToken);
        }
        finally
        {
            connection.Finish();
            await sending;
        }
    }

    /// <summary>Exchanges the hellos and lets the app catch up.</summary>
    /// <returns>Why the app cannot stay, or nothing if all is well.</returns>
    private async Task<GoodbyeReason?> WelcomeAsync(LiveConnection connection, CancellationToken cancellationToken)
    {
        ReceiveResult<AppMessage> first = await connection.ReceiveAsync(cancellationToken);
        if (first.Message?.Hello is not AppHello hello)
        {
            return GoodbyeReason.InvalidMessage;
        }

        VersionMatch match = ProtocolVersion.Compare(hello.ProtocolVersion, hello.OldestProtocolVersion);
        if (match != VersionMatch.Fits)
        {
            return match == VersionMatch.OtherSideOutdated ? GoodbyeReason.AppOutdated : GoodbyeReason.NodeOutdated;
        }

        long last = await _connections.FollowAsync(connection, cancellationToken);
        return await _catchUp.TryRunAsync(connection, hello.SeenEvents, last, cancellationToken)
            ? null
            : GoodbyeReason.SessionEnded;
    }

    /// <summary>Handles the messages of the app one after the other, until either side ends the connection.</summary>
    private async Task AnswerRequestsAsync(LiveConnection connection, CancellationToken cancellationToken)
    {
        while (!connection.IsEnding)
        {
            await connection.WaitForSlowDeviceAsync(cancellationToken);
            ReceiveResult<AppMessage> result = await connection.ReceiveAsync(cancellationToken);
            if (result.Outcome == ReceiveOutcome.Closed)
            {
                return;
            }

            if (connection.IsEnding)
            {
                // The goodbye was said while this waited, so it comes too late.
                break;
            }

            if (result.Message is AppMessage message)
            {
                await HandleAsync(connection, message, cancellationToken);
            }
            else
            {
                connection.SayGoodbye(GoodbyeReason.InvalidMessage);
            }
        }

        await connection.WaitForCloseAsync(cancellationToken);
    }

    private async Task HandleAsync(LiveConnection connection, AppMessage message, CancellationToken cancellationToken)
    {
        switch (message.ContentCase)
        {
            case AppMessage.ContentOneofCase.Request:
                Reply reply = connection.TryCountRequest()
                    ? await _requests.AnswerAsync(connection.Session, message.Request, cancellationToken)
                    : new Reply
                    {
                        RequestId = message.Request.RequestId,
                        Error = ErrorCode.TryAgain,
                        WaitSeconds = 1,
                    };
                connection.Send(new NodeMessage { Reply = reply }.ToByteArray());
                if (message.Request.MarkRead is not null && reply.Error == ErrorCode.Unspecified)
                {
                    _signals.MoveReadMarker(connection, message.Request);
                }

                break;

            case AppMessage.ContentOneofCase.Signal:
                if (message.Signal.SignOfLife is not null)
                {
                    _connections.SendSignOfLife(connection);
                }
                else if (message.Signal.Typing is Typing typing && connection.TryCountRequest())
                {
                    await _signals.ShowTypingAsync(connection.Session.Account, typing, cancellationToken);
                }

                break;

            case AppMessage.ContentOneofCase.Hello:
                // Only the first message can be a hello.
                connection.SayGoodbye(GoodbyeReason.InvalidMessage);
                break;

            default:
                // From a newer app. It gets no answer, because only requests have one.
                break;
        }
    }
}
