using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Gateway;
using Tavrn.Node.Presence;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>The live connections of a Node with real accounts, without the web server around them.</summary>
internal sealed class TestGateway : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _running = [];
    private readonly List<IDisposable> _open = [];
    private EventFeed? _feed;
    private LiveGateway? _gateway;
    private PresenceFeed? _presence;

    public TestAccounts Accounts { get; } = new();

    public LiveConnections Connections { get; } = new();

    public EventFeed Feed => _feed!;

    /// <summary>Does not run by itself, so that its signals cannot turn up in the middle of a test.</summary>
    public PresenceFeed Presence => _presence!;

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        await Accounts.OpenAsync(cancellationToken);
        var messages = new EventMessages(Accounts.Permissions, Accounts.Clock);
        _feed = new EventFeed(Accounts.Database, Connections, messages, NullLogger<EventFeed>.Instance);
        await _feed.LoadAsync(cancellationToken);
        await _feed.StartAsync(cancellationToken);

        var servers = new ServerRequests(Accounts.Database, Accounts.Services, Accounts.Clock);
        _presence = new PresenceFeed(
            Accounts.Database,
            Connections,
            Accounts.Online,
            Accounts.Permissions,
            Accounts.Clock);
        var requests = new LiveRequests(
            Accounts.CreateOwnAccount(),
            servers,
            _presence,
            Accounts.Database,
            NullLogger<LiveRequests>.Instance);
        var catchUp = new CatchUp(Accounts.Database, _feed, messages, Accounts.Permissions);
        var signals = new LiveSignals(Accounts.Database, Connections, Accounts.Permissions, Accounts.Clock);
        _gateway = new LiveGateway(Connections, catchUp, requests, signals, Accounts.Clock);
    }

    /// <summary>
    /// Logs a device in. A login is an event too. It has been passed on when this ends, so it cannot turn up in the
    /// middle of a test.
    /// </summary>
    public async Task<Session> StartSessionAsync(AccountId account, CancellationToken cancellationToken)
    {
        Session session = await Accounts.StartSessionAsync(account, cancellationToken);
        long login = await Accounts.Database.ReadAsync(EventLog.ReadNewest, cancellationToken);
        await WaitUntilPassedOnAsync(session, login, cancellationToken);
        return session;
    }

    /// <summary>Waits until the feed has handled an event, because it runs beside the test.</summary>
    public async Task WaitUntilPassedOnAsync(Session session, long eventId, CancellationToken cancellationToken)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(10));
        TestApp app = await ConnectAsync(session, patience.Token);
        await app.SayHelloAsync(patience.Token);
        var signOfLife = new AppMessage { Signal = new AppSignal { SignOfLife = new AppSignOfLife() } };
        ulong passedOn;
        do
        {
            await app.SendAsync(signOfLife, patience.Token);
            NodeMessage message;
            do
            {
                message = await app.ReceiveAsync(patience.Token);
            }
            while (message.Signal is null);

            passedOn = message.Signal.SignOfLife.LastEventId;
        }
        while (passedOn < (ulong)eventId);

        app.Abort();
        await app.NodeSide.WaitAsync(patience.Token);
    }

    /// <summary>Connects a device, but does not say hello.</summary>
    public async Task<TestApp> ConnectAsync(Session session, CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        var appClient = new TcpClient();
        await appClient.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cancellationToken);
        TcpClient nodeClient = await listener.AcceptTcpClientAsync(cancellationToken);

        var nodeSocket = WebSocket.CreateFromStream(nodeClient.GetStream(), new WebSocketCreationOptions
        {
            IsServer = true,
        });
        var appSocket = WebSocket.CreateFromStream(appClient.GetStream(), new WebSocketCreationOptions());
        _open.AddRange([nodeClient, appClient]);

        Task running = RunAsync(nodeSocket, nodeClient, session);
        _running.Add(running);
        return new TestApp(appSocket, Feed.LogId, running);
    }

    /// <summary>Adds an event about an account, as if something about it had changed.</summary>
    public async Task<long> AddEventAsync(
        AccountId account,
        CancellationToken cancellationToken,
        EventKind kind = EventKind.AccountChanged)
    {
        return await Accounts.Database.WriteAsync(
            connection =>
            {
                EventLog.Add(connection, kind, account);
                return EventLog.ReadNewest(connection);
            },
            cancellationToken);
    }

    /// <summary>
    /// Adds events that are all about something else, because an app only gets the last of several events that say the
    /// same.
    /// </summary>
    /// <returns>The number of the last event.</returns>
    public async Task<long> AddDifferentEventsAsync(AccountId account, int count, CancellationToken cancellationToken)
    {
        ServerNumber server = await Accounts.CreateServerAsync(account, "Events", cancellationToken);
        for (int i = 1; i <= count; i++)
        {
            // There is no such member, so the app is told that someone has left.
            int member = i;
            await Accounts.Database.WriteAsync(
                connection =>
                {
                    EventLog.AddForServer(connection, EventKind.MemberChanged, server, member);
                    return true;
                },
                cancellationToken);
        }

        return await Accounts.Database.ReadAsync(EventLog.ReadNewest, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _open.ForEach(one => one.Dispose());
        await Task.WhenAll(_running);
        await Feed.StopAsync(CancellationToken.None);
        Feed.Dispose();
        Presence.Dispose();
        _stop.Dispose();
        Connections.Dispose();
        await Accounts.DisposeAsync();
    }

    private async Task RunAsync(WebSocket socket, TcpClient client, Session session)
    {
        using (client)
        using (socket)
        {
            await _gateway!.RunAsync(socket, session, _stop.Token);
        }
    }
}
