using System.Net;
using Microsoft.AspNetCore.Connections;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Web;
using Xunit;

namespace Tavrn.Node.Tests.Web;

public sealed class ConnectionRuleTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void IsAllowed_KeepsBrowsersWorkingAndTheNodeProtected(int mostPerAddress, bool isAllowed)
    {
        Assert.Equal(isAllowed, ConnectionRule.IsAllowed(mostPerAddress));
    }

    [Fact]
    public async Task Save_IsKeptForTheNextStart()
    {
        var rule = new ConnectionRule(_test.Database);
        await rule.LoadAsync(TestEnd);
        Assert.Equal(50, rule.MostPerAddress);

        await rule.SaveAsync(20, TestEnd);
        Assert.Equal(20, rule.MostPerAddress);

        var restarted = new ConnectionRule(_test.Database);
        await restarted.LoadAsync(TestEnd);
        Assert.Equal(20, restarted.MostPerAddress);
    }

    [Fact]
    public async Task Run_AtTheLimit_RefusesUntilAConnectionEnds()
    {
        var rule = new ConnectionRule(_test.Database);
        await rule.SaveAsync(10, TestEnd);
        var end = new TaskCompletionSource();
        Task[] open = [.. Enumerable.Range(0, 10).Select(_ => RunAsync(rule, "192.0.2.1", _ => end.Task))];

        Assert.False(await IsLetInAsync(rule, "192.0.2.1"));
        Assert.True(await IsLetInAsync(rule, "192.0.2.2"));

        end.SetResult();
        await Task.WhenAll(open);
        Assert.True(await IsLetInAsync(rule, "192.0.2.1"));
    }

    private static async Task<bool> IsLetInAsync(ConnectionRule rule, string address)
    {
        bool isLetIn = false;
        await RunAsync(rule, address, _ =>
        {
            isLetIn = true;
            return Task.CompletedTask;
        });
        return isLetIn;
    }

    private static async Task RunAsync(ConnectionRule rule, string address, ConnectionDelegate next)
    {
        await using var connection = new TestConnection
        {
            RemoteEndPoint = new IPEndPoint(IPAddress.Parse(address), 1234),
        };

        bool isLetIn = false;
        await rule.RunAsync(connection, letIn =>
        {
            isLetIn = true;
            return next(letIn);
        });
        Assert.NotEqual(isLetIn, connection.IsAborted);
    }

    /// <summary>The original aborts in the background, which fails if the test has already ended by then.</summary>
    private sealed class TestConnection : DefaultConnectionContext
    {
        public bool IsAborted { get; private set; }

        public override void Abort(ConnectionAbortedException abortReason)
        {
            IsAborted = true;
        }
    }
}
