using Microsoft.Extensions.Logging.Abstractions;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Backups;
using Tavrn.Node.Setup;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Chat;
using Xunit;

namespace Tavrn.Node.Tests.Backups;

/// <summary>A Node with the Server "Tavern" and people who chat, which makes backups.</summary>
internal sealed class TestBackups : IAsyncDisposable
{
    /// <summary>As fast as the machine can.</summary>
    public const double FullSpeed = 1;

    public const string RecoveryPassword = "another long password";

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public TestChat Chat { get; } = new();

    public TestAccounts Accounts => Chat.Servers.Accounts;

    public NodeBackups Backups { get; private set; } = null!;

    public DataFolder DataFolder { get; private set; } = null!;

    /// <summary>Where the backups are without other settings.</summary>
    public string Folder => Path.Combine(Accounts.FolderPath, "backups");

    public async Task OpenAsync()
    {
        await Chat.OpenAsync();
        await File.WriteAllTextAsync(Path.Combine(Accounts.FolderPath, "settings.json"), "{}", TestEnd);
        DataFolder = DataFolder.Open(Accounts.FolderPath);
        Backups = new NodeBackups(
            Accounts.Database,
            DataFolder,
            Accounts.Keys,
            Accounts.Files,
            Accounts.Clock,
            NullLogger<NodeBackups>.Instance);
    }

    /// <summary>Makes a backup that must work, and returns its file.</summary>
    public async Task<string> CreateAsync()
    {
        Accounts.Clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(BackupProblem.None, await Backups.CreateAsync(FullSpeed, TestEnd));
        return List()[0].Path;
    }

    /// <summary>Lists the backups, the newest first.</summary>
    public IReadOnlyList<StoredBackup> List()
    {
        return new BackupFolder(Folder, BackupMaker.Program).List();
    }

    public async Task SaveSettingsAsync(BackupSettings settings)
    {
        await Accounts.Database.WriteAsync(
            connection =>
            {
                settings.Write(connection);
                return true;
            },
            TestEnd);
    }

    public async Task<List<Deletion>> ListDeletionsAsync()
    {
        return await Accounts.Database.ReadAsync(DeletionStore.List, TestEnd);
    }

    public async Task<BackupFailure?> ReadFailureAsync()
    {
        return await Accounts.Database.ReadAsync(BackupFailure.Read, TestEnd);
    }

    public BackupSchedule CreateSchedule(NodeSetup setup)
    {
        return new BackupSchedule(
            Accounts.Database,
            Backups,
            setup,
            new NodeDoor(isOpen: true),
            Accounts.Mail,
            Accounts.Clock);
    }

    /// <summary>The setup of the Node. It is done, unless the test loads it while there is no Node Admin.</summary>
    public NodeSetup CreateSetup()
    {
        return new NodeSetup(
            new SetupInvitation(DataFolder),
            Accounts.Accounts,
            legalPage: null!,
            signUpPolicy: null!,
            Accounts.Database,
            Accounts.Keys,
            Accounts.Clock);
    }

    /// <summary>Writes the file that a Node Admin keeps, and returns its path.</summary>
    public string SaveRecoveryFile()
    {
        string path = Path.Combine(Accounts.FolderPath, "recovery.json");
        File.WriteAllBytes(path, Accounts.Keys.CreateRecoveryFile(RecoveryPassword, Accounts.Clock));
        return path;
    }

    public async ValueTask DisposeAsync()
    {
        Backups?.Dispose();
        await Chat.DisposeAsync();
    }
}
