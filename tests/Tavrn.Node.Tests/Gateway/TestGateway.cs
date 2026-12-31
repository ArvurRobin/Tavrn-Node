using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Gateway;
using Tavrn.Node.Tests.Accounts;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>The live connections of a Node with real accounts, without the web server around them.</summary>
internal sealed class TestGateway : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _running = [];
    private readonly List<IDisposable> _open = [];
    private EventFeed? _feed;
    private LiveGateway? _gateway;

    public TestAccounts Accounts { get; } = new();

    public LiveConnections Connections { get; } = new();

    public EventFeed Feed => _feed!;

    public async Task OpenAsync(CancellationToken cancellationToken)
    {
        await Accounts.OpenAsync(cancellationToken);
        _feed = new EventFeed(Accounts.Database, Connections, NullLogger<EventFeed>.Instance);
        await _feed.LoadAsync(cancellationToken);
        await _feed.StartAsync(cancellationToken);

        var requests = new LiveRequests(Accounts.CreateOwnAccount(), NullLogger<LiveRequests>.Instance);
        var catchUp = new CatchUp(Accounts.Database, _feed);
        _gateway = new LiveGateway(Connections, catchUp, requests, Accounts.Clock);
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
    public async Task<long> AddEventAsync(AccountId account, CancellationToken cancellationToken)
    {
        return await Accounts.Database.WriteAsync(
            connection =>
            {
                EventLog.Add(connection, EventKind.AccountChanged, account);
                return EventLog.ReadNewest(connection);
            },
            cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _open.ForEach(one => one.Dispose());
        await Task.WhenAll(_running);
        await Feed.StopAsync(CancellationToken.None);
        Feed.Dispose();
        _stop.Dispose();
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
