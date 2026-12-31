using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Node.Accounts;
using Tavrn.Node.Gateway;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

public sealed class LiveConnectionCareTests : IAsyncLifetime
{
    private readonly TestGateway _test = new();
    private readonly ApplicationLifetime _lifetime = new(NullLogger<ApplicationLifetime>.Instance);
    private LiveConnectionCare? _care;
    private Session _session = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        AccountId anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
        _session = await _test.Accounts.StartSessionAsync(anna, TestEnd);
        _care = new LiveConnectionCare(_test.Connections, _test.Accounts.Sessions, _test.Accounts.Clock, _lifetime);
    }

    public async ValueTask DisposeAsync()
    {
        _care?.Dispose();
        await _test.DisposeAsync();
    }

    [Fact]
    public async Task Visitor_WhoDoesNotSayHello_IsDisconnectedAfterTenSeconds()
    {
        TestApp app = await _test.ConnectAsync(_session, TestEnd);

        await PassTimeAsync(TimeSpan.FromSeconds(9));
        Assert.False(app.NodeSide.IsCompleted);

        await PassTimeAsync(TimeSpan.FromSeconds(1));
        await app.NodeSide.WaitAsync(TestEnd);
    }

    [Fact]
    public async Task App_ThatGivesSignsOfLife_StaysAndASilentOneMustGo()
    {
        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd);
        var sign = new AppMessage { Signal = new AppSignal { SignOfLife = new AppSignOfLife() } };
        for (int i = 0; i < 5; i++)
        {
            await PassTimeAsync(LiveConnection.PauseBetweenSignsOfLife);
            await app.SendAsync(sign, TestEnd);
            Assert.NotNull((await app.ReceiveAsync(TestEnd)).Signal.SignOfLife);
        }

        await PassTimeAsync(LiveConnection.PauseBetweenSignsOfLife * 3);

        Assert.Equal(GoodbyeReason.TooSilent, await app.ReceiveGoodbyeAsync(TestEnd));
    }

    [Fact]
    public async Task App_ThatIgnoresTheGoodbye_IsDisconnectedAfterFiveSeconds()
    {
        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd);
        _lifetime.StopApplication();
        Assert.Equal(GoodbyeReason.NodeStopping, (await app.ReceiveAsync(TestEnd)).Goodbye.Reason);
        Assert.False(app.NodeSide.IsCompleted);

        await PassTimeAsync(TimeSpan.FromSeconds(5));

        await app.NodeSide.WaitAsync(TestEnd);
    }

    [Fact]
    public async Task Session_StaysAliveWhileItsDeviceIsConnected()
    {
        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd);
        for (int day = 0; day < 100; day++)
        {
            await PassTimeAsync(TimeSpan.FromSeconds(80));
            await app.SendAsync(
                new AppMessage { Signal = new AppSignal { SignOfLife = new AppSignOfLife() } },
                TestEnd);
            await app.ReceiveAsync(TestEnd);
            _test.Connections.ListAll().ForEach(one => one.SessionCheckedAt -= TimeSpan.FromDays(1));
        }

        string sql = $"SELECT last_used_at FROM sessions WHERE session_id = {_session.Id}";
        var lastUsedAt = DateTimeOffset.FromUnixTimeMilliseconds((long)await _test.Accounts.ReadAsync(sql, TestEnd));
        Assert.True(_test.Accounts.Clock.Now - lastUsedAt < TimeSpan.FromMinutes(5));
        Assert.False(app.NodeSide.IsCompleted);
    }

    private async Task PassTimeAsync(TimeSpan time)
    {
        _test.Accounts.Clock.Now += time;
        await _care!.CheckAsync(TestEnd);
    }
}
