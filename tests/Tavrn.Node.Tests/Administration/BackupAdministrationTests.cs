using System.Text;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Backups;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Backups;
using Tavrn.Node.Tests.Updates;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

public sealed class BackupAdministrationTests : IAsyncLifetime
{
    private readonly TestBackups _test = new();
    private readonly TestLifetime _lifetime = new();
    private BackupAdministration _administration = null!;
    private Session _nodeAdmin = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _administration = new BackupAdministration(
            Accounts.Database,
            _test.Backups,
            Accounts.Keys,
            Accounts.SecondFactor,
            _lifetime,
            Accounts.Clock);
        AccountId robin = await Accounts.SignUpAsync("Robin", TestEnd);
        _nodeAdmin = await Accounts.StartSessionAsync(robin, TestEnd);
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Dispose();
        await _test.DisposeAsync();
    }

    [Fact]
    public async Task Read_ShowsBackupsAndWarnsAfterTwoMissedNights()
    {
        BackupState empty = await _administration.ReadAsync(TestEnd);
        Assert.Equal((BackupSettings.Default, _test.Folder), (empty.Settings, empty.Folder));
        Assert.Empty(empty.Backups);
        Assert.False(empty.IsOverdue);

        await _test.CreateAsync();
        Accounts.Clock.Now += TimeSpan.FromHours(48);
        BackupState fresh = await _administration.ReadAsync(TestEnd);
        Assert.True(Assert.Single(fresh.Backups).SizeBytes > 0);
        Assert.False(fresh.IsOverdue);

        Accounts.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.True((await _administration.ReadAsync(TestEnd)).IsOverdue);
    }

    [Fact]
    public async Task Save_WithAnotherFolder_UsesAndLogsIt()
    {
        string folder = Path.Combine(Accounts.FolderPath, "other", "disk");
        BackupSettings settings = BackupSettings.Default with { Folder = $" {folder} ", Hour = 5 };

        Assert.Equal(AdministrationError.None, await SaveAsync(settings, Accounts.ShowNextCode()));

        BackupState state = await _administration.ReadAsync(TestEnd);
        Assert.Equal((folder, 5), (state.Folder, state.Settings.Hour));
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Equal(1L, await CountLoggedAsync(LoggedAction.NodeSettingsChanged));
    }

    [Fact]
    public async Task Save_WithWrongValuesCodeOrFolder_ChangesNothing()
    {
        string blocked = Path.Combine(Accounts.FolderPath, "file");
        await File.WriteAllTextAsync(blocked, "", TestEnd);
        string untouched = Path.Combine(Accounts.FolderPath, "untouched");
        BackupSettings settings = BackupSettings.Default;

        Assert.Equal(
            AdministrationError.InvalidBackupSettings,
            await SaveAsync(settings with { Days = 0 }, Accounts.ShowNextCode()));
        Assert.Equal(
            AdministrationError.WrongCode,
            await SaveAsync(settings with { Folder = untouched }, "000000"));
        Assert.Equal(
            AdministrationError.BackupFolderUnusable,
            await SaveAsync(settings with { Folder = Path.Combine(blocked, "x") }, Accounts.ShowNextCode()));

        Assert.False(Directory.Exists(untouched), "Without a valid code, nothing on the machine changes.");
        Assert.Equal(settings, (await _administration.ReadAsync(TestEnd)).Settings);
    }

    [Fact]
    public async Task Start_MakesABackupInTheBackgroundAndRefusesASecondOne()
    {
        Assert.Equal(AdministrationError.None, await _administration.StartAsync(_nodeAdmin, TestEnd));
        while (_test.Backups.IsRunning)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestEnd);
        }

        Assert.Single((await _administration.ReadAsync(TestEnd)).Backups);
        Assert.Equal(1L, await CountLoggedAsync(LoggedAction.BackupStarted));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
        Task<BackupProblem> slow = _test.Backups.CreateAsync(share: 0.000_1, stop.Token);
        Assert.Equal(AdministrationError.BackupRunning, await _administration.StartAsync(_nodeAdmin, TestEnd));
        Assert.True((await _administration.ReadAsync(TestEnd)).IsRunning);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => slow);
    }

    [Fact]
    public async Task CreateRecoveryFile_ReturnsAFileThatOpensTheBackups()
    {
        (AdministrationProblem problem, CreatedRecoveryFile? created) =
            await CreateRecoveryFileAsync(TestBackups.RecoveryPassword, Accounts.ShowNextCode());

        Assert.Equal(AdministrationError.None, problem.Error);
        byte[] file = Encoding.UTF8.GetBytes(created!.RecoveryFile);
        RecoveryFile.TryOpen(file, TestBackups.RecoveryPassword, out RecoveryKeys? keys);
        using (keys)
        {
            Assert.Equal(Accounts.Keys.BackupKey.Bytes, keys!.BackupKeys[0].Bytes);
        }

        Assert.Equal(1L, await CountLoggedAsync(LoggedAction.RecoveryFileCreated));
    }

    [Theory]
    [InlineData("too short", true, nameof(AdministrationError.InvalidRecoveryPassword))]
    [InlineData(TestBackups.RecoveryPassword, false, nameof(AdministrationError.WrongCode))]
    public async Task CreateRecoveryFile_WithAWrongPasswordOrCode_ReturnsNothing(
        string password,
        bool hasCode,
        string error)
    {
        (AdministrationProblem problem, CreatedRecoveryFile? created) =
            await CreateRecoveryFileAsync(password, hasCode ? Accounts.ShowNextCode() : "000000");

        Assert.Equal(error, problem.Error.ToString());
        Assert.Null(created);
        Assert.Equal(0L, await CountLoggedAsync(LoggedAction.RecoveryFileCreated));
    }

    private async Task<AdministrationError> SaveAsync(BackupSettings settings, string code)
    {
        return (await _administration.SaveAsync(_nodeAdmin, new SaveBackupRequest(settings, code), TestEnd)).Error;
    }

    private Task<(AdministrationProblem Problem, CreatedRecoveryFile? File)> CreateRecoveryFileAsync(
        string password,
        string code)
    {
        return _administration.CreateRecoveryFileAsync(_nodeAdmin, new RecoveryFileRequest(password, code), TestEnd);
    }

    private async Task<long> CountLoggedAsync(LoggedAction action)
    {
        return (long)await Accounts.ReadAsync(
            $"SELECT COUNT(*) FROM action_log WHERE action = {(int)action}",
            TestEnd);
    }
}
