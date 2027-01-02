using System.Security.Cryptography;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

public sealed class FileCleanerTests : IAsyncLifetime
{
    private readonly TestFiles _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private AccountId Anna => _test.Chat.Anna;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Content_StaysUntilNothingUsesItAnyMore()
    {
        ulong first = await _test.SendAsync(Anna, await _test.UploadAsync(Anna, [1, 2, 3]));
        ulong second = await _test.SendAsync(Anna, await _test.UploadAsync(Anna, [1, 2, 3]));

        await _test.Chat.DeleteAsync(Anna, first);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(1, _test.CountFiles());

        await _test.Chat.DeleteAsync(Anna, second);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(0, _test.CountFiles());
        Assert.Equal(0, await _test.Chat.CountAsync("files"));
    }

    [Fact]
    public async Task Uploads_ThatNobodyUses_AreGoneAfterADay()
    {
        ulong finished = await _test.UploadAsync(Anna, [1]);
        ulong unfinished = await _test.StartAsync(Anna, size: 10);
        await _test.SendPartAsync(Anna, unfinished, offset: 0, new byte[5]);

        _test.Accounts.Clock.Now += TimeSpan.FromHours(23);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(2, await _test.Chat.CountAsync("uploads"));
        Assert.Single(_test.Accounts.Files.ListUploads());

        _test.Accounts.Clock.Now += TimeSpan.FromHours(1);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(0, await _test.Chat.CountAsync("uploads"));
        Assert.Empty(_test.Accounts.Files.ListUploads());
        Assert.Equal(0, _test.CountFiles());
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        Assert.Equal(ErrorCode.NotFound, await FailToSendAsync(finished));
    }

    [Fact]
    public async Task CancelledUpload_LeavesNothingOnTheDisk()
    {
        ulong upload = await _test.StartAsync(Anna, size: 10);
        await _test.SendPartAsync(Anna, upload, offset: 0, new byte[5]);

        var cancel = new Request { CancelUpload = new CancelUploadRequest { UploadId = upload } };
        await _test.Chat.Servers.SucceedAsync(Anna, cancel);
        await _test.Cleaner.RunOnceAsync(TestEnd);

        Assert.Empty(_test.Accounts.Files.ListUploads());
    }

    [Fact]
    public async Task ContentThatNobodyKnows_IsRemovedOnceADay()
    {
        ulong known = await _test.UploadAsync(Anna, [1]);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        await AddUnknownAsync();

        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(2, _test.CountFiles());

        _test.Accounts.Clock.Now += TimeSpan.FromHours(23);
        await _test.SendAsync(Anna, known);
        _test.Accounts.Clock.Now += TimeSpan.FromHours(1);
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(1, _test.CountFiles());
        await _test.LoadAsync(Anna, known);
    }

    [Fact]
    public async Task DeletedServer_GivesItsFilesBack()
    {
        await _test.SendAsync(Anna, await _test.UploadAsync(Anna, [1]));
        await _test.AddItemAsync(_test.Chat.Owner, ItemKind.Sticker, "wave", Pictures.Png());
        await _test.UploadAsync(Anna, [2]);

        // What is left of a Server after its time in the archive.
        await _test.Accounts.Database.WriteAsync(
            connection =>
            {
                var number = new ServerNumber(1);
                ServerStore.Remove(connection, number);
                return true;
            },
            TestEnd);
        await _test.Cleaner.RunOnceAsync(TestEnd);

        Assert.Equal(0, _test.CountFiles());
        Assert.Equal(0, await _test.Chat.CountAsync("files"));
    }

    private async Task AddUnknownAsync()
    {
        byte[] hash = SHA256.HashData("unknown"u8);
        string path = _test.Accounts.Files.PathOf(hash);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "unknown", TestEnd);
    }

    private Task<ErrorCode> FailToSendAsync(ulong upload)
    {
        return _test.Chat.Servers.FailAsync(Anna, _test.Write([upload]));
    }
}
