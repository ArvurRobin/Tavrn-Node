using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Gateway;

/// <summary>An app that loses its connection must miss nothing.</summary>
public sealed class CatchUpTests : IAsyncLifetime
{
    private readonly TestGateway _test = new();
    private AccountId _anna;
    private Session _session = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _anna = await _test.Accounts.SignUpAsync("Anna", TestEnd);
        _session = await _test.StartSessionAsync(_anna, TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Return_GetsEveryMissedEventOfTheOwnAccountOnly()
    {
        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);
        long seen = await _test.AddEventAsync(_anna, TestEnd);
        long first = await _test.AddEventAsync(_anna, TestEnd, EventKind.SessionsChanged);
        await _test.AddEventAsync(bert, TestEnd);
        long second = await _test.AddEventAsync(_anna, TestEnd);
        long last = await _test.AddEventAsync(bert, TestEnd);
        await _test.WaitUntilPassedOnAsync(_session, last, TestEnd);

        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        NodeHello hello = await app.SayHelloAsync(TestEnd, seen);

        Assert.True(hello.IsResumed);
        Assert.Equal((ulong)first, (await app.ReceiveAsync(TestEnd)).Event.EventId);
        Assert.Equal((ulong)second, (await app.ReceiveAsync(TestEnd)).Event.EventId);
        // Moves the app past the events of others, so that it stays recent enough to return again.
        Assert.Equal((ulong)last, (await app.ReceiveAsync(TestEnd)).Signal.SignOfLife.LastEventId);
    }

    [Fact]
    public async Task Return_AfterTheSameChangedOften_GetsOnlyTheLastOfThem()
    {
        long seen = await _test.AddEventAsync(_anna, TestEnd);
        await _test.AddEventAsync(_anna, TestEnd);
        await _test.AddEventAsync(_anna, TestEnd);
        long last = await _test.AddEventAsync(_anna, TestEnd);
        await _test.WaitUntilPassedOnAsync(_session, last, TestEnd);

        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd, seen);

        Assert.Equal((ulong)last, (await app.ReceiveAsync(TestEnd)).Event.EventId);
        Assert.Equal((ulong)last, (await app.ReceiveAsync(TestEnd)).Signal.SignOfLife.LastEventId);
    }

    [Fact]
    public async Task Return_AfterMoreEventsThanFitIntoOneRead_GetsAll()
    {
        long seen = await _test.AddEventAsync(_anna, TestEnd);
        long last = await _test.AddDifferentEventsAsync(_anna, 600, TestEnd);

        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd, seen);
        for (long expected = seen + 1; expected <= last; expected++)
        {
            NodeMessage message = await app.ReceiveAsync(TestEnd);
            if (message.Event is null)
            {
                // The sign of life between catching up and following.
                message = await app.ReceiveAsync(TestEnd);
            }

            Assert.Equal((ulong)expected, message.Event!.EventId);
        }
    }

    [Fact]
    public async Task Return_AfterTooLong_MustLoadEverythingAnew()
    {
        long old = await _test.AddEventAsync(_anna, TestEnd);
        await _test.AddEventAsync(_anna, TestEnd);
        await RemoveOldEventsAsync();
        _test.Accounts.Clock.Now += EventLog.Lifetime;
        long recent = await _test.AddEventAsync(_anna, TestEnd);
        await RemoveOldEventsAsync();
        await _test.WaitUntilPassedOnAsync(_session, recent, TestEnd);

        TestApp late = await _test.ConnectAsync(_session, TestEnd);
        TestApp justInTime = await _test.ConnectAsync(_session, TestEnd);

        Assert.False((await late.SayHelloAsync(TestEnd, old)).IsResumed);
        Assert.True((await justInTime.SayHelloAsync(TestEnd, recent - 1)).IsResumed);
        Assert.Equal((ulong)recent, (await justInTime.ReceiveAsync(TestEnd)).Event.EventId);
    }

    [Fact]
    public async Task Return_WhenAllEventsWereDeleted_OnlyFitsTheNewestNumber()
    {
        long newest = await _test.AddEventAsync(_anna, TestEnd);
        await _test.WaitUntilPassedOnAsync(_session, newest, TestEnd);
        await RemoveOldEventsAsync();
        _test.Accounts.Clock.Now += EventLog.Lifetime;
        await RemoveOldEventsAsync();

        TestApp late = await _test.ConnectAsync(_session, TestEnd);
        TestApp current = await _test.ConnectAsync(_session, TestEnd);

        Assert.False((await late.SayHelloAsync(TestEnd, newest - 1)).IsResumed);
        Assert.True((await current.SayHelloAsync(TestEnd, newest)).IsResumed);
        Assert.True(await _test.AddEventAsync(_anna, TestEnd) > newest, "No number may ever come back.");
    }

    [Fact]
    public async Task Return_WithANumberFromTheFuture_MustLoadEverythingAnew()
    {
        TestApp app = await _test.ConnectAsync(_session, TestEnd);

        Assert.False((await app.SayHelloAsync(TestEnd, long.MaxValue)).IsResumed);
    }

    [Fact]
    public async Task SignOfLife_NamesTheLastEventOfTheNode()
    {
        AccountId bert = await _test.Accounts.SignUpAsync("Bert", TestEnd);
        TestApp app = await _test.ConnectAsync(_session, TestEnd);
        await app.SayHelloAsync(TestEnd);
        long last = await _test.AddEventAsync(bert, TestEnd);
        await _test.WaitUntilPassedOnAsync(_session, last, TestEnd);

        var sign = new AppMessage { Signal = new AppSignal { SignOfLife = new AppSignOfLife() } };
        await app.SendAsync(sign, TestEnd);

        Assert.Equal((ulong)last, (await app.ReceiveAsync(TestEnd)).Signal.SignOfLife.LastEventId);
    }

    [Fact]
    public async Task App_ThatKeepsLosingItsConnection_GetsEveryEventInOrderAndOnlyOnce()
    {
        // The Server on which the events happen begins with an event of its own.
        const int EventCount = 2_001;
        long before = await _test.AddEventAsync(_anna, TestEnd);
        await _test.WaitUntilPassedOnAsync(_session, before, TestEnd);
        Task<long> adding = Task.Run(
            () => _test.AddDifferentEventsAsync(_anna, EventCount - 1, TestEnd),
            TestEnd);

        long seen = before;
        int received = 0;
        int connections = 0;
        while (received < EventCount)
        {
            TestApp app = await _test.ConnectAsync(_session, TestEnd);
            NodeHello hello = await app.SayHelloAsync(TestEnd, seen);
            Assert.True(hello.IsResumed);
            connections++;

            // Each connection lasts for a different number of messages, so it breaks at every possible point.
            for (int i = 0; i < 1 + (connections * 7 % 90) && received < EventCount; i++)
            {
                NodeMessage message = await app.ReceiveAsync(TestEnd);
                if (message.Event is Event change)
                {
                    Assert.Equal((ulong)seen + 1, change.EventId);
                    seen++;
                    received++;
                }
                else
                {
                    // A number that is too high would make the app skip events.
                    Assert.Equal((ulong)seen, message.Signal.SignOfLife.LastEventId);
                }
            }

            app.Abort();
        }

        Assert.Equal(await adding, seen);
        Assert.True(connections > 10);
    }

    private async Task RemoveOldEventsAsync()
    {
        await _test.Accounts.Database.WriteAsync(
            connection => EventLog.RemoveOld(connection, _test.Accounts.Clock.Now),
            TestEnd);
    }
}
