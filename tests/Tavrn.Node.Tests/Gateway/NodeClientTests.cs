using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Tavrn.Client;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>Connects real clients to the finished program, the way the apps will.</summary>
public sealed class NodeClientTests : IAsyncLifetime
{
    private readonly RunningNode _node = new();
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
    private string[] _backupCodes = [];
    private NodeChannel _channel = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
        _backupCodes = await _node.SetUpAsync(TestEnd);
        _channel = await _node.OpenChannelAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _stop.Dispose();
        _channel.Dispose();
        _node.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Client_LosesItsConnectionAndMissesNothing()
    {
        string phoneKey = await LogInAsync(0);
        string laptopKey = await LogInAsync(1);
        var phone = new Listener();
        var laptop = new Listener();
        var phoneClient = new NodeClient(_channel, phoneKey, seenEvents: null, phone);
        var laptopClient = new NodeClient(_channel, laptopKey, seenEvents: null, laptop);
        _ = phoneClient.RunAsync(_stop.Token);
        _ = laptopClient.RunAsync(_stop.Token);
        Assert.False((await phone.Hellos.ReceiveAsync(TestEnd)).IsResumed);
        await laptop.Hellos.ReceiveAsync(TestEnd);

        // The client says hello before it has finished connecting. An answer proves that there is something to break.
        await phoneClient.SendAsync(new Request(), TestEnd);
        phoneClient.DropConnection();
        Reply reply = await laptopClient.ChangeUsernameAsync("Robin2", _backupCodes[2], TestEnd);
        Assert.Equal(ErrorCode.Unspecified, reply.Error);

        Assert.Equal("Robin2", (await phone.Events.ReceiveAsync(TestEnd)).AccountChanged.Username);
        NodeHello second = await phone.Hellos.ReceiveAsync(TestEnd);
        Assert.True(second.IsResumed);
        Assert.Equal("Robin2", (await laptop.Events.ReceiveAsync(TestEnd)).AccountChanged.Username);
    }

    [Fact]
    public async Task Client_ContinuesAfterARestartOfTheNode()
    {
        string key = await LogInAsync(0);
        var listener = new Listener();
        var client = new NodeClient(_channel, key, seenEvents: null, listener);
        _ = client.RunAsync(_stop.Token);
        await listener.Hellos.ReceiveAsync(TestEnd);

        await _node.RestartAsync(TestEnd);

        // Asked while the client is still without a connection, so the request has to wait for it.
        Reply reply = await client.ChangeUsernameAsync("Robin2", _backupCodes[1], TestEnd);
        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        Assert.True((await listener.Hellos.ReceiveAsync(TestEnd)).IsResumed);
        Assert.Equal("Robin2", (await listener.Events.ReceiveAsync(TestEnd)).AccountChanged.Username);
    }

    [Fact]
    public async Task Client_EndsWhenItsDeviceIsLoggedOut()
    {
        string key = await LogInAsync(0);
        var listener = new Listener();
        var client = new NodeClient(_channel, key, seenEvents: null, listener);
        Task<ClientEnd> running = client.RunAsync(_stop.Token);
        await listener.Hellos.ReceiveAsync(TestEnd);

        Assert.True(await NodeLogin.LogOutAsync(_channel, key, TestEnd));

        Assert.Equal(ClientEnd.SessionEnded, await running);
        // The key is worthless from now on.
        var secondTry = new NodeClient(_channel, key, seenEvents: null, listener);
        Assert.Equal(ClientEnd.SessionEnded, await secondTry.RunAsync(_stop.Token));
    }

    [Fact]
    public async Task Login_WithWrongPassword_NamesTheReason()
    {
        LoginAnswer answer = await NodeLogin.LogInAsync(_channel, "Robin", "wrong", _backupCodes[0], "Test", TestEnd);

        Assert.Null(answer.SessionKey);
        Assert.Equal("wrongLogin", answer.Error);
    }

    [Fact]
    public async Task Channel_WhenSomeoneElseAnswers_SendsNothing()
    {
        string key = await LogInAsync(0);
        KeyFingerprint someoneElse = KeyFingerprint.From([1, 2, 3]);
        using var channel = new NodeChannel(_node.Address, someoneElse);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            NodeLogin.LogInAsync(channel, "Robin", RunningNode.Password, _backupCodes[1], "Test", TestEnd));
        Assert.True(channel.HasWrongKey);

        var client = new NodeClient(channel, key, seenEvents: null, new Listener());
        Assert.Equal(ClientEnd.WrongKey, await client.RunAsync(_stop.Token));

        // The code was not used up, because it never reached the Node.
        await LogInAsync(1);
    }

    [Fact]
    public async Task Fingerprint_IsTheSameAfterARestartAndStandsInTheLog()
    {
        KeyFingerprint before = await NodeChannel.ReadKeyAsync(_node.Address, TestEnd);
        await _node.RestartAsync(TestEnd);

        Assert.Equal(before, await NodeChannel.ReadKeyAsync(_node.Address, TestEnd));
        Assert.Contains(before.Text, _node.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskedToStop_SaysGoodbyeToAppsAndEndsQuickly()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no stop signal that a test can send.");
        }

        string key = await LogInAsync(0);
        var listener = new Listener();
        _ = new NodeClient(_channel, key, seenEvents: null, listener).RunAsync(_stop.Token);
        await listener.Hellos.ReceiveAsync(TestEnd);

        long startedAt = Environment.TickCount64;
        _node.Program.AskToStop();

        Assert.Equal(ExitCode.Success, await _node.Program.WaitForExitAsync(TestEnd));
        Assert.True(Environment.TickCount64 - startedAt < 4_000, "The Node must not wait for the time limit.");
        Assert.DoesNotContain("ERROR", _node.ReadLog(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("own", HttpStatusCode.SwitchingProtocols)]
    [InlineData("http://evil.example", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Forbidden)]
    public async Task Browser_CanOnlyConnectFromTheOwnPages(string? origin, HttpStatusCode expected)
    {
        var login = new JsonObject
        {
            ["username"] = "Robin",
            ["password"] = RunningNode.Password,
            ["code"] = _backupCodes[0],
            ["deviceName"] = "Test",
            ["isBrowser"] = true,
        };
        using HttpResponseMessage response = await _node.Browser.PostAsJsonAsync("/api/login", login, TestEnd);
        string cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var socket = new ClientWebSocket();
        socket.Options.Proxy = null;
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.SetRequestHeader("Cookie", cookie);
        if (origin is not null)
        {
            string value = origin == "own" ? _node.Browser.BaseAddress!.GetLeftPart(UriPartial.Authority) : origin;
            socket.Options.SetRequestHeader("Origin", value);
        }

        Exception? error = await Record.ExceptionAsync(() => socket.ConnectAsync(PlainAddress(), TestEnd));

        Assert.Equal(expected, socket.HttpStatusCode);
        Assert.Equal(expected == HttpStatusCode.SwitchingProtocols, error is null);
    }

    [Fact]
    public async Task Visitor_WithoutLoginOrWithoutWebSocket_IsRefused()
    {
        using HttpResponseMessage withoutLogin = await _node.Browser.GetAsync("/connect", TestEnd);
        Assert.Equal(HttpStatusCode.Unauthorized, withoutLogin.StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/connect");
        request.Headers.Add("Authorization", $"Bearer {await LogInAsync(0)}");
        using HttpResponseMessage withoutWebSocket = await _node.Browser.SendAsync(request, TestEnd);
        Assert.Equal(HttpStatusCode.BadRequest, withoutWebSocket.StatusCode);
    }

    [Fact]
    public async Task Port_AcceptsOnlyTheNewestEncryption()
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(_node.Address.Host, _node.Address.Port, TestEnd);
        await using var old = new SslStream(tcp.GetStream());

        bool hasShownKey = false;
        await Assert.ThrowsAnyAsync<Exception>(() => old.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = ConnectionRules.AppTlsName,
                EnabledSslProtocols = SslProtocols.Tls12,
                RemoteCertificateValidationCallback = (_, _, _, _) =>
                {
                    hasShownKey = true;
                    return false;
                },
            },
            TestEnd));
        Assert.False(hasShownKey, "The Node must refuse before it shows its key.");
    }

    private Uri PlainAddress()
    {
        return new UriBuilder(_node.Browser.BaseAddress!) { Scheme = "ws", Path = ConnectionRules.Path }.Uri;
    }

    private async Task<string> LogInAsync(int codeIndex)
    {
        LoginAnswer answer = await NodeLogin.LogInAsync(
            _channel,
            "Robin",
            RunningNode.Password,
            _backupCodes[codeIndex],
            "Test",
            TestEnd);
        Assert.Null(answer.Error);
        return answer.SessionKey!;
    }

    private sealed class Listener : INodeListener
    {
        public Inbox<NodeHello> Hellos { get; } = new();

        public Inbox<Event> Events { get; } = new();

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

        public Task OnDisconnectedAsync()
        {
            return Task.CompletedTask;
        }
    }

    /// <summary>Lets a test wait for the next thing that a listener hears.</summary>
    private sealed class Inbox<T>
    {
        private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(20);

        private readonly Channel<T> _items = System.Threading.Channels.Channel.CreateUnbounded<T>();

        public void Add(T item)
        {
            _items.Writer.TryWrite(item);
        }

        public Task<T> ReceiveAsync(CancellationToken cancellationToken)
        {
            return _items.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(s_patience, cancellationToken);
        }
    }
}
