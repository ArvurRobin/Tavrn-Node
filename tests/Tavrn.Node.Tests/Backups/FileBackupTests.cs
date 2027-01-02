using Tavrn.Node.Accounts;
using Tavrn.Node.Backups;
using Tavrn.Node.Tests.Files;
using Xunit;

namespace Tavrn.Node.Tests.Backups;

/// <summary>The encrypted copies of uploaded files beside the backups.</summary>
public sealed class FileBackupTests : IAsyncLifetime
{
    private readonly TestBackups _test = new();
    private readonly TestFiles _files;

    public FileBackupTests()
    {
        _files = new TestFiles(_test.Chat);
    }

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private AccountId Anna => _test.Chat.Anna;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _files.Attach();
    }

    public ValueTask DisposeAsync()
    {
        _files.Cleaner.Dispose();
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Files_AreCopiedOnceAndEncrypted()
    {
        await _files.SendAsync(Anna, await _files.UploadAsync(Anna, "a very private file"u8.ToArray()));
        await _test.CreateAsync();
        string copy = Assert.Single(ListCopies());
        DateTime written = File.GetLastWriteTimeUtc(copy);

        await _files.SendAsync(Anna, await _files.UploadAsync(Anna, "another one"u8.ToArray()));
        await _test.CreateAsync();

        Assert.Equal(2, ListCopies().Length);
        Assert.Equal(written, File.GetLastWriteTimeUtc(copy));
        Assert.DoesNotContain("private", await File.ReadAllTextAsync(copy, TestEnd), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Copies_StayAsLongAsABackupNeedsThem()
    {
        await _test.SaveSettingsAsync(BackupSettings.Default with { Days = 2, Weeks = 0 });
        ulong message = await _files.SendAsync(Anna, await _files.UploadAsync(Anna, [1]));
        await _test.CreateAsync();
        await _test.Chat.DeleteAsync(Anna, message);
        await _files.Cleaner.RunOnceAsync(TestEnd);

        _test.Accounts.Clock.Now += TimeSpan.FromDays(1);
        await _test.CreateAsync();
        Assert.Single(ListCopies());

        for (int day = 0; day < 5; day++)
        {
            _test.Accounts.Clock.Now += TimeSpan.FromDays(1);
            await _test.CreateAsync();
        }

        Assert.Empty(ListCopies());
    }

    [Fact]
    public async Task DamagedFile_DoesNotStopTheBackup()
    {
        await _files.UploadAsync(Anna, [1]);
        await _files.UploadAsync(Anna, [2]);
        string[] paths = [.. _test.Accounts.Files.ListContents().Select(content => content.Path)];
        await File.WriteAllBytesAsync(paths[0], [9], TestEnd);

        await _test.CreateAsync();
        Assert.Single(ListCopies());

        // Also if it is gone altogether.
        File.Delete(paths[0]);
        await _test.CreateAsync();
        Assert.Single(ListCopies());
    }

    private string[] ListCopies()
    {
        return Directory.GetFiles(
            Path.Combine(_test.Folder, BackupMaker.Program + "-files"),
            "*",
            SearchOption.AllDirectories);
    }
}
