using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Files;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

public sealed class UploadTests : IAsyncLifetime
{
    private static readonly byte[] s_content = [.. Enumerable.Range(0, 200_000).Select(number => (byte)(number * 7))];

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
    public async Task Upload_InSeveralParts_ArrivesAsItWas()
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);

        Assert.Equal(0, await ReadOffsetAsync(upload));
        await _test.SendPartAsync(Anna, upload, offset: 0, s_content.AsMemory(0, 70_000));
        Assert.Equal(70_000, await ReadOffsetAsync(upload));
        ReceivedPart last = await _test.SendPartAsync(Anna, upload, offset: 70_000, s_content.AsMemory(70_000));

        Assert.Equal(new ReceivedPart(s_content.Length), last);
        Assert.Equal(s_content.Length, await ReadOffsetAsync(upload));
        await _test.SendAsync(Anna, upload);
        Assert.Equal(s_content, (await _test.LoadAsync(_test.Chat.Ben, upload)).Content);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(11)]
    public async Task Part_ThatBeginsSomewhereElse_IsNotTaken(long offset)
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);
        await _test.SendPartAsync(Anna, upload, offset: 0, s_content.AsMemory(0, 10));

        ReceivedPart part = await _test.SendPartAsync(Anna, upload, offset, s_content.AsMemory(0, 5));

        Assert.Equal(new ReceivedPart(Offset: 10, IsConflict: true), part);
        Assert.Equal(10, await ReadOffsetAsync(upload));
    }

    [Fact]
    public async Task Upload_ThatBrokeBeforeTheAnswer_CanBeFinishedWithAnEmptyPart()
    {
        ulong upload = await _test.UploadAsync(Anna, s_content);

        Assert.Equal(
            new ReceivedPart(s_content.Length),
            await _test.SendPartAsync(Anna, upload, s_content.Length, ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public async Task Upload_LongerThanAnnounced_EndsThere()
    {
        ulong upload = await _test.StartAsync(Anna, size: 10);

        ReceivedPart part = await _test.SendPartAsync(Anna, upload, offset: 0, s_content);

        Assert.Equal(new ReceivedPart(Offset: 10), part);
        await _test.SendAsync(Anna, upload);
        Assert.Equal(10, (await _test.LoadAsync(Anna, upload)).Content.Length);
    }

    [Fact]
    public async Task Upload_OfSomeoneElseOrOfAnotherServer_DoesNotExist()
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);
        ByteString inn = await _test.Chat.Servers.CreateServerAsync(Anna, "Inn");

        Assert.Equal(ErrorCode.NotFound, await FailAsync(_test.Chat.Ben, upload, s_content));
        Assert.Equal(ErrorCode.NotFound, await FailAsync(_test.Chat.Owner, upload, s_content));
        Assert.Equal(ErrorCode.NotFound, await FailAsync(Anna, upload, s_content, inn));
        Assert.Equal(ErrorCode.NotFound, await FailAsync(Anna, upload + 1, s_content));
        Assert.Equal(0, await ReadOffsetAsync(upload));
    }

    [Fact]
    public async Task Upload_AfterLeavingTheServer_IsRefused()
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);
        await _test.Chat.Servers.SucceedAsync(Anna, new Request { LeaveServer = new LeaveServerRequest() });

        Assert.Equal(ErrorCode.NotFound, await FailAsync(Anna, upload, s_content));
    }

    [Fact]
    public async Task Cancel_EndsTheUploadAndGivesTheStorageBack()
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);
        Assert.Equal(s_content.Length, await _test.ReadStoredBytesAsync());

        var cancel = new Request { CancelUpload = new CancelUploadRequest { UploadId = upload } };
        await _test.Chat.Servers.SucceedAsync(Anna, cancel);

        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        Assert.Equal(ErrorCode.NotFound, await FailAsync(Anna, upload, s_content));
    }

    [Theory]
    [InlineData("", 10, ErrorCode.InvalidText)]
    [InlineData("../secret", 10, ErrorCode.InvalidText)]
    [InlineData("a\\b", 10, ErrorCode.InvalidText)]
    [InlineData("empty.txt", 0, ErrorCode.InvalidRequest)]
    [InlineData("film.mp4", 25 * 1024 * 1024 + 1, ErrorCode.FileTooLarge)]
    [InlineData("film.mp4", long.MaxValue, ErrorCode.FileTooLarge)]
    public async Task Start_WithAWrongNameOrSize_IsRefused(string name, long size, ErrorCode expected)
    {
        var start = new StartUploadRequest { ChannelId = _test.Chat.Channel, Name = name, Size = (ulong)size };

        Assert.Equal(expected, await FailToStartAsync(start));
    }

    [Fact]
    public async Task Start_ForNothingOrForTwoThings_IsRefused()
    {
        var nothing = new StartUploadRequest { Name = "a", Size = 1 };
        var both = new StartUploadRequest
        {
            ChannelId = _test.Chat.Channel,
            ItemKind = ItemKind.Sticker,
            Name = "a",
            Size = 1,
        };

        Assert.Equal(ErrorCode.InvalidRequest, await FailToStartAsync(nothing));
        Assert.Equal(ErrorCode.InvalidRequest, await FailToStartAsync(both));
    }

    [Fact]
    public async Task Start_InAHiddenChannelOrWithoutPermission_IsRefused()
    {
        ulong hidden = await _test.Chat.CreateHiddenChannelAsync("secret");
        Assert.Equal(
            ErrorCode.NotFound,
            await FailToStartAsync(new StartUploadRequest { ChannelId = hidden, Name = "a", Size = 1 }));

        await ForbidFilesAsync(_test.Chat.Channel, PermissionLevels.FilesDownload);
        Assert.Equal(
            ErrorCode.NotAllowed,
            await FailToStartAsync(new StartUploadRequest { ChannelId = _test.Chat.Channel, Name = "a", Size = 1 }));
    }

    [Fact]
    public async Task Start_BeyondTheStorageOfTheServer_IsRefusedUntilThereIsRoom()
    {
        const long Megabyte = 1024 * 1024;
        await _test.SetAsync(ServerSetting.StorageMegabytes, 1);
        ulong first = await _test.StartAsync(Anna, Megabyte - 10);
        var second = new StartUploadRequest { ChannelId = _test.Chat.Channel, Name = "a", Size = 11 };

        Assert.Equal(ErrorCode.StorageFull, await FailToStartAsync(second));

        var cancel = new Request { CancelUpload = new CancelUploadRequest { UploadId = first } };
        await _test.Chat.Servers.SucceedAsync(Anna, cancel);
        await _test.StartAsync(Anna, size: 11);
    }

    [Fact]
    public async Task Start_WithAnAlmostFullDisk_IsRefused()
    {
        // What is on its way counts as well.
        _test.Accounts.FreeDiskBytes = ContentFolder.ReservedBytes + 100;
        ulong first = await _test.StartAsync(Anna, size: 60);
        var second = new StartUploadRequest { ChannelId = _test.Chat.Channel, Name = "a", Size = 41 };
        Assert.Equal(ErrorCode.NodeFull, await FailToStartAsync(second));

        // Something else has filled the disk meanwhile.
        _test.Accounts.FreeDiskBytes = ContentFolder.ReservedBytes + 59;
        Assert.Equal(ErrorCode.NodeFull, await FailAsync(Anna, first, new byte[60]));
    }

    [Fact]
    public async Task Start_WithTooManyUnusedUploads_IsRefused()
    {
        for (int i = 0; i < 30; i++)
        {
            await _test.StartAsync(Anna, size: 1);
        }

        var start = new StartUploadRequest { ChannelId = _test.Chat.Channel, Name = "a", Size = 1 };
        Assert.Equal(ErrorCode.TooMany, await FailToStartAsync(start));
        await _test.StartAsync(_test.Chat.Ben, size: 1);
    }

    [Fact]
    public async Task SameContent_LiesOnTheDiskOnce()
    {
        ulong first = await _test.UploadAsync(Anna, s_content, "one.bin");
        ulong second = await _test.UploadAsync(_test.Chat.Ben, s_content, "two.bin");

        Assert.Equal(1, _test.CountFiles());
        Assert.Equal(2 * s_content.Length, await _test.ReadStoredBytesAsync());
        await _test.SendAsync(Anna, first);
        await _test.SendAsync(_test.Chat.Ben, second);
        Assert.Equal(s_content, (await _test.LoadAsync(Anna, second)).Content);
    }

    [Fact]
    public async Task NewConnection_TakesOverFromTheOldOne()
    {
        ulong upload = await _test.StartAsync(Anna, s_content.Length);
        var silent = new SilentStream(s_content.AsMemory(0, 65_536));
        Task<ReceivedPart> old = _test.Receiver.ReceiveAsync(
            Anna,
            _test.IdOf(),
            upload,
            offset: 0,
            _ =>
            {
            },
            silent,
            TestEnd);
        await silent.WhenWaiting.WaitAsync(TestEnd);

        // The first try only learns how much the old one has saved.
        ReceivedPart first = await _test.SendPartAsync(Anna, upload, offset: 0, s_content);
        ReceivedPart second = await _test.SendPartAsync(Anna, upload, first.Offset, s_content.AsMemory(65_536));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => old);
        Assert.Equal(new ReceivedPart(65_536, IsConflict: true), first);
        Assert.Equal(new ReceivedPart(s_content.Length), second);
    }

    [Fact]
    public async Task RunningUploads_AreLimitedPerAccount()
    {
        for (int i = 0; i < 10; i++)
        {
            Assert.NotNull(await _test.Running.TryBeginAsync(Anna, 1000 + i, TestEnd));
        }

        ulong upload = await _test.StartAsync(Anna, size: 1);
        Assert.Equal(ErrorCode.TryAgain, await FailAsync(Anna, upload, new byte[1]));
        await _test.UploadAsync(_test.Chat.Ben, new byte[1]);
    }

    [Theory]
    [InlineData(ItemKind.Sticker, 127, 200)]
    [InlineData(ItemKind.Sticker, 513, 200)]
    [InlineData(ItemKind.Emoji, 32, 129)]
    [InlineData(ItemKind.Emoji, 31, 32)]

    // A GIF has to move, so a PNG is none.
    [InlineData(ItemKind.Gif, 300, 300)]
    public async Task Item_WithAWrongSizeOrType_IsRefusedAndForgotten(ItemKind kind, int width, int height)
    {
        byte[] picture = Pictures.Png(width, height);
        ulong upload = await _test.StartAsync(_test.Chat.Owner, kind, picture.Length);

        Assert.Equal(ErrorCode.WrongFileType, await FailAsync(_test.Chat.Owner, upload, picture));

        Assert.Equal(ErrorCode.NotFound, await FailAsync(_test.Chat.Owner, upload, picture));
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        Assert.Equal(0, _test.CountFiles());
    }

    [Fact]
    public async Task Item_ThatIsNoPictureOrTooLarge_IsRefused()
    {
        ulong upload = await _test.StartAsync(_test.Chat.Owner, ItemKind.Sticker, s_content.Length);
        Assert.Equal(ErrorCode.WrongFileType, await FailAsync(_test.Chat.Owner, upload, s_content));

        var start = new StartUploadRequest { ItemKind = ItemKind.Emoji, Name = "a", Size = (256 * 1024) + 1 };
        Assert.Equal(
            ErrorCode.FileTooLarge,
            await _test.Chat.Servers.FailAsync(_test.Chat.Owner, new Request { StartUpload = start }));
    }

    private async Task ForbidFilesAsync(ulong channel, int level)
    {
        var rule = new ChannelRule
        {
            RoleId = await _test.Chat.Servers.FindRoleAsync(RoleKind.User),
            Levels = { TestServers.Level(Permission.Files, level) },
        };
        await _test.Chat.Servers.SetRuleAsync(channel, rule);
    }

    private Task<long> ReadOffsetAsync(ulong upload)
    {
        return _test.Receiver.ReadOffsetAsync(Anna, _test.IdOf(), upload, TestEnd);
    }

    private Task<ErrorCode> FailToStartAsync(StartUploadRequest start)
    {
        return _test.Chat.Servers.FailAsync(Anna, new Request { StartUpload = start });
    }

    private async Task<ErrorCode> FailAsync(
        AccountId account,
        ulong upload,
        byte[] content,
        ByteString? server = null)
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(
            () => _test.SendPartAsync(account, upload, offset: 0, content, server));
        return refusal.Error;
    }
}
