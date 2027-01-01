using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Node.Mail;
using Tavrn.Node.Tests.Mail;
using Tavrn.Node.Updates;
using Xunit;

namespace Tavrn.Node.Tests.Updates;

public sealed class UpdateScheduleTests : IAsyncLifetime
{
    private readonly TestUpdates _test = new();
    private readonly TestMailServer _mail = new();
    private UpdateSchedule _schedule = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    /// <summary>The current hour, in which an automatic installation is due.</summary>
    private int ThisHour => TimeZoneInfo.ConvertTime(_test.Node.Accounts.Clock.Now, TimeZoneInfo.Local).Hour;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        await _test.Node.Accounts.SetUpMailAsync(
            _mail.Port,
            TestMailServer.Username,
            TestMailServer.Password,
            MailEncryption.None,
            TestEnd);
        await _test.Node.Accounts.SignUpAsync("Robin", TestEnd);
        await _test.Node.Accounts.RunAsync(
            "UPDATE accounts SET is_node_admin = 1, email = 'robin@example.org' WHERE username = 'Robin'",
            TestEnd);
        _schedule = CreateSchedule();
    }

    public async ValueTask DisposeAsync()
    {
        _schedule.Dispose();
        await _test.DisposeAsync();
        await _mail.DisposeAsync();
    }

    [Fact]
    public async Task Notify_TellsOncePerVersionAndInstallsNothing()
    {
        _test.Releases.Publish("2.0.0");
        await _schedule.RunOnceAsync(TestEnd);
        await _schedule.RunOnceAsync(TestEnd);

        // Also after a restart.
        using UpdateSchedule restarted = CreateSchedule();
        await restarted.RunOnceAsync(TestEnd);
        Assert.Contains("2.0.0", Assert.Single(_mail.Messages), StringComparison.Ordinal);

        _test.Releases.Publish("2.1.0");
        _test.Node.Accounts.Clock.Now += TimeSpan.FromDays(1);
        await _schedule.RunOnceAsync(TestEnd);

        Assert.Equal(2, _mail.Messages.Count);
        Assert.Null(_test.Updates.Prepared);
    }

    [Fact]
    public async Task Check_HappensOnceADay()
    {
        _test.Releases.Publish("1.0.0");
        await _schedule.RunOnceAsync(TestEnd);
        int count = _test.Server.RequestCount;

        _test.Node.Accounts.Clock.Now += TimeSpan.FromHours(23);
        await _schedule.RunOnceAsync(TestEnd);
        Assert.Equal(count, _test.Server.RequestCount);

        _test.Node.Accounts.Clock.Now += TimeSpan.FromHours(1);
        await _schedule.RunOnceAsync(TestEnd);
        Assert.Equal(2 * count, _test.Server.RequestCount);
    }

    [Fact]
    public async Task Off_NeverAsks()
    {
        await SaveAsync(new UpdateSettings(UpdateMode.Off, ThisHour));
        _test.Releases.Publish("2.0.0");

        await _schedule.RunOnceAsync(TestEnd);

        Assert.Equal(0, _test.Server.RequestCount);
        Assert.Empty(_mail.Messages);
    }

    [Fact]
    public async Task Auto_InstallsOnlyInTheChosenHour()
    {
        await SaveAsync(new UpdateSettings(UpdateMode.Auto, (ThisHour + 1) % 24));
        _test.Releases.Publish("2.0.0");

        await _schedule.RunOnceAsync(TestEnd);
        Assert.Null(_test.Updates.Prepared);

        _test.Node.Accounts.Clock.Now += TimeSpan.FromHours(1);
        await _schedule.RunOnceAsync(TestEnd);
        Assert.Equal(new Version(2, 0, 0), _test.Updates.Prepared);
    }

    [Fact]
    public async Task Auto_NeverRepeatsAVersionThatDidNotWork()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_test.Node.DataFolder.Path, "update.json"),
            """{ "failed": "2.0.0" }""",
            TestEnd);
        await SaveAsync(new UpdateSettings(UpdateMode.Auto, ThisHour));
        _test.Releases.Publish("2.0.0");

        await _schedule.RunOnceAsync(TestEnd);

        Assert.Equal("2.0.0", _test.Updates.FailedVersion);
        Assert.Equal("2.0.0", _test.Updates.Status.NewVersion);
        Assert.Null(_test.Updates.Prepared);
    }

    [Fact]
    public async Task Start_AfterAFailedUpdate_TellsTheNodeAdmins()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_test.Node.DataFolder.Path, "update.json"),
            """{ "failed": "2.0.0" }""",
            TestEnd);

        await _schedule.StartAsync(TestEnd);
        while (_mail.Messages.Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestEnd);
        }

        await _schedule.StopAsync(TestEnd);
        Assert.Contains("did not work on this machine", Assert.Single(_mail.Messages), StringComparison.Ordinal);
    }

    private UpdateSchedule CreateSchedule()
    {
        return new UpdateSchedule(
            _test.Node.Accounts.Database,
            _test.Updates,
            new NodeDoor(isOpen: true),
            _test.Node.Accounts.Mail,
            _test.Node.Accounts.Clock,
            NullLogger<UpdateSchedule>.Instance);
    }

    private async Task SaveAsync(UpdateSettings settings)
    {
        await _test.Node.Accounts.Database.WriteAsync(
            connection =>
            {
                settings.Write(connection);
                return true;
            },
            TestEnd);
    }
}
