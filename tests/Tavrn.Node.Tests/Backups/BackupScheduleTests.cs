using System.Globalization;
using Tavrn.Node.Backups;
using Tavrn.Node.Mail;
using Tavrn.Node.Setup;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Backups;

public sealed class BackupScheduleTests : IAsyncLifetime
{
    private readonly TestBackups _test = new();
    private NodeSetup? _setup;
    private BackupSchedule? _schedule;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _setup = _test.CreateSetup();
        _schedule = _test.CreateSchedule(_setup);
    }

    public async ValueTask DisposeAsync()
    {
        _schedule!.Dispose();
        _setup!.Dispose();
        await _test.DisposeAsync();
    }

    [Theory]
    [InlineData("2027-01-15T12:00:00Z", "2027-01-15T03:00:00+01:00")]
    [InlineData("2027-01-15T02:00:00Z", "2027-01-15T03:00:00+01:00")]
    [InlineData("2027-01-15T01:59:59Z", "2027-01-14T03:00:00+01:00")]
    [InlineData("2027-07-15T01:00:00Z", "2027-07-15T03:00:00+02:00")]
    [InlineData("2027-07-15T00:59:59Z", "2027-07-14T03:00:00+02:00")]
    public void FindLastPlanned_FollowsTheTimeOfTheMachine(string now, string planned)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        DateTimeOffset found = BackupSchedule.FindLastPlanned(3, Parse(now), zone);

        Assert.Equal(Parse(planned), found);
    }

    [Fact]
    public async Task Run_MakesOneBackupPerNightAndCatchesUpOnAMissedOne()
    {
        await RunAsync();
        Assert.Single(_test.List());

        await RunAsync();
        Assert.Single(_test.List());

        _test.Accounts.Clock.Now += TimeSpan.FromDays(1);
        await RunAsync();
        await RunAsync();
        Assert.Equal(2, _test.List().Count);
    }

    [Fact]
    public async Task Run_WhenSwitchedOffOrBeforeTheSetup_MakesNone()
    {
        await _test.SaveSettingsAsync(BackupSettings.Default with { IsOn = false });
        await RunAsync();

        await _test.SaveSettingsAsync(BackupSettings.Default);
        await _setup!.LoadAsync(TestEnd);
        Assert.True(_setup.IsOpen);
        await RunAsync();

        Assert.Empty(_test.List());
    }

    [Fact]
    public async Task Run_WhenItFails_TriesAgainAfterAnHourAndTellsTheNodeAdminsOnce()
    {
        await using var mail = new TestMailServer();
        await PrepareMailAsync(mail);
        string blocked = Path.Combine(_test.Accounts.FolderPath, "file");
        await File.WriteAllTextAsync(blocked, "", TestEnd);
        await _test.SaveSettingsAsync(BackupSettings.Default with { Folder = Path.Combine(blocked, "backups") });

        await RunAsync();
        BackupFailure first = (await _test.ReadFailureAsync())!;
        _test.Accounts.Clock.Now += TimeSpan.FromMinutes(59);
        await RunAsync();
        Assert.Equal(first, await _test.ReadFailureAsync());
        _test.Accounts.Clock.Now += TimeSpan.FromMinutes(2);
        await RunAsync();
        Assert.NotEqual(first, await _test.ReadFailureAsync());

        string message = Assert.Single(mail.Messages);
        Assert.Contains("could not make a backup", message, StringComparison.Ordinal);
        Assert.Contains("robin@example.org", message, StringComparison.Ordinal);
    }

    private static DateTimeOffset Parse(string time)
    {
        return DateTimeOffset.Parse(time, CultureInfo.InvariantCulture);
    }

    private Task RunAsync()
    {
        return _schedule!.RunOnceAsync(TestEnd);
    }

    private async Task PrepareMailAsync(TestMailServer mail)
    {
        await _test.Accounts.SetUpMailAsync(
            mail.Port,
            TestMailServer.Username,
            TestMailServer.Password,
            MailEncryption.None,
            TestEnd);
        await _test.Accounts.SignUpAsync("Robin", TestEnd);
        await _test.Accounts.RunAsync(
            "UPDATE accounts SET is_node_admin = 1, email = 'robin@example.org' WHERE username = 'Robin'",
            TestEnd);
    }
}
