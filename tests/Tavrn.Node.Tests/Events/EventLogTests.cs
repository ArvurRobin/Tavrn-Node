using System.Reflection;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Protocol;
using Xunit;

namespace Tavrn.Node.Tests.Events;

public sealed class EventLogTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private AccountId _anna;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _anna = await _test.SignUpAsync("Anna", TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Change_ThatIsUndone_LeavesNoEvent()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await _test.Database.WriteAsync<int>(
            connection =>
            {
                Usernames.Change(connection, _anna, "Annika", _test.Clock.Now);
                throw new InvalidOperationException("Something went wrong afterwards.");
            },
            TestEnd));

        Assert.Equal(0L, await _test.Database.ReadAsync(EventLog.ReadNewest, TestEnd));
    }

    [Fact]
    public async Task RemoveOld_KeepsEventsForAtLeastSevenDays()
    {
        // The Node runs its clean-up once a day.
        for (int day = 1; day <= 20; day++)
        {
            await _test.Database.WriteAsync(
                connection =>
                {
                    EventLog.Add(connection, EventKind.AccountChanged, _anna);
                    return EventLog.RemoveOld(connection, _test.Clock.Now);
                },
                TestEnd);
            _test.Clock.Now += TimeSpan.FromDays(1);
        }

        // Event 20 is one day old now, and event 14 is seven days old.
        Assert.Equal(14L, await _test.ReadAsync("SELECT MIN(event_id) FROM event_log", TestEnd));
        Assert.Equal(7L, await _test.ReadAsync("SELECT COUNT(*) FROM event_marks", TestEnd));
    }

    [Fact]
    public async Task HandledActions_AreForgottenAfterSevenDays()
    {
        var action = ActionId.Create();
        await _test.Database.WriteAsync(
            connection =>
            {
                HandledActions.Add(connection, _anna, action, outcome: 2, _test.Clock.Now);
                return true;
            },
            TestEnd);

        Assert.Equal(2, await FindAsync(action));
        _test.Clock.Now += EventLog.Lifetime - TimeSpan.FromHours(1);
        Assert.Equal(2, await FindAsync(action));
        _test.Clock.Now += TimeSpan.FromHours(1);
        Assert.Null(await FindAsync(action));
    }

    [Theory]
    [InlineData("ReadNextSql", "SEARCH event_log USING INTEGER PRIMARY KEY (rowid>?)")]
    [InlineData("RemoveOldSql", "SEARCH event_log USING INTEGER PRIMARY KEY (rowid<?)")]
    [InlineData("ReadOldestSql", "SEARCH event_log")]
    public async Task Queries_UseAnIndex(string name, string expected)
    {
        FieldInfo sql = typeof(EventLog).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!;

        string plan = await _test.ExplainAsync((string)sql.GetValue(null)!, TestEnd);

        Assert.StartsWith(expected, plan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadMissed_UsesAnIndexForEachOfItsParts()
    {
        string plan = await _test.ExplainAsync(EventLog.ReadMissedSql, TestEnd);

        Assert.Contains("SEARCH event_log USING INDEX event_log_by_account", plan, StringComparison.Ordinal);
        Assert.Contains("SEARCH event_log USING INDEX event_log_by_server", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("SCAN", plan, StringComparison.Ordinal);
    }

    private async Task<long?> FindAsync(ActionId action)
    {
        return await _test.Database.WriteAsync(
            connection =>
            {
                HandledActions.RemoveOld(connection, _test.Clock.Now);
                return HandledActions.Find(connection, _anna, action);
            },
            TestEnd);
    }
}
