using Tavrn.Hosting.Updates;
using Tavrn.Node.Backups;
using Tavrn.Node.Updates;
using Xunit;

namespace Tavrn.Node.Tests.Updates;

public sealed class NodeUpdatesTests : IAsyncLifetime
{
    private readonly TestUpdates _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private UpdateStatus Status => _test.Updates.Status;

    private string ProgramFolder => new UpdateFiles(_test.Node.DataFolder).ProgramFolder;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData("0.9.0", null)]
    [InlineData("1.0.0", null)]
    [InlineData("1.0.1", "1.0.1")]
    public async Task Check_OffersOnlyNewerVersions(string published, string? offered)
    {
        _test.Releases.Publish(published);

        await _test.Updates.CheckAsync(TestEnd);

        Assert.Equal((offered, UpdateProblem.None), (Status.NewVersion, Status.Problem));
        Assert.Equal(_test.Node.Accounts.Clock.Now.ToUnixTimeMilliseconds(), Status.CheckedAt);
    }

    [Fact]
    public async Task Check_WithoutAnAnswerOrWithAForeignSignature_SaysWhatIsWrong()
    {
        await _test.Updates.CheckAsync(TestEnd);
        Assert.Equal(UpdateProblem.Unreachable, Status.Problem);

        _test.Releases.Publish("2.0.0");
        await File.WriteAllTextAsync(
            Path.Combine(_test.Releases.Folder, ReleaseSource.SignatureName),
            "wrong",
            TestEnd);
        await _test.Updates.CheckAsync(TestEnd);
        Assert.Equal((null, UpdateProblem.WrongSignature), (Status.NewVersion, Status.Problem));
    }

    [Fact]
    public async Task Install_MakesABackupAndEndsTheNodeForTheNewVersion()
    {
        Release release = _test.Releases.Publish("2.0.0");
        await _test.Updates.CheckAsync(TestEnd);

        await _test.Updates.InstallAsync(TestEnd);

        Assert.True(_test.Lifetime.ApplicationStopping.IsCancellationRequested);
        Assert.Equal(release.Version, _test.Updates.Prepared);
        Assert.True(Status.IsInstalling);
        Assert.Single(_test.Node.List());
        Assert.NotNull(new InstalledPrograms(ProgramFolder, _test.Releases.Trust).FindStart(release.Version));
        Assert.Empty(Directory.GetFiles(_test.Node.DataFolder.Path, "update-download*"));
    }

    [Fact]
    public async Task Install_WithoutABackup_KeepsTheOldVersion()
    {
        string blocked = Path.Combine(_test.Node.DataFolder.Path, "file");
        await File.WriteAllTextAsync(blocked, "", TestEnd);
        await _test.Node.SaveSettingsAsync(
            BackupSettings.Default with { Folder = Path.Combine(blocked, "backups") });
        _test.Releases.Publish("2.0.0");
        await _test.Updates.CheckAsync(TestEnd);

        await _test.Updates.InstallAsync(TestEnd);

        AssertNotInstalled(UpdateProblem.NoBackup);
    }

    [Fact]
    public async Task Install_OfAPackageThatHasChanged_KeepsTheOldVersion()
    {
        _test.Releases.Publish("2.0.0");
        await _test.Updates.CheckAsync(TestEnd);
        string package = _test.Releases.PackageFile("2.0.0");
        byte[] content = await File.ReadAllBytesAsync(package, TestEnd);
        content[^1] ^= 1;
        await File.WriteAllBytesAsync(package, content, TestEnd);

        await _test.Updates.InstallAsync(TestEnd);

        AssertNotInstalled(UpdateProblem.DamagedDownload);
        Assert.Empty(_test.Node.List());
        Assert.Empty(Directory.GetFiles(_test.Node.DataFolder.Path, "update-download*"));
    }

    [Fact]
    public async Task Install_WithoutANewVersion_DoesNothing()
    {
        await _test.Updates.InstallAsync(TestEnd);

        AssertNotInstalled(UpdateProblem.None);
    }

    [Fact]
    public async Task WithoutAStarter_NothingIsPossibleAndNobodyIsAsked()
    {
        await using var test = new TestUpdates();
        await test.OpenAsync(hasStarter: false);

        await test.Updates.CheckAsync(TestEnd);

        Assert.False(test.Updates.IsPossible);
        Assert.Equal(0, test.Server.RequestCount);
        Assert.Null(test.Updates.Status.CheckedAt);
    }

    private void AssertNotInstalled(UpdateProblem problem)
    {
        Assert.Equal((false, problem), (Status.IsInstalling, Status.Problem));
        Assert.Null(_test.Updates.Prepared);
        Assert.False(_test.Lifetime.ApplicationStopping.IsCancellationRequested);
    }
}
