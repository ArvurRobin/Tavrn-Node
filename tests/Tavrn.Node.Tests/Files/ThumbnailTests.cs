using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

/// <summary>Each channel can have a small picture, set by those who may edit channels.</summary>
public sealed class ThumbnailTests : IAsyncLifetime
{
    private readonly TestFiles _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestServers Servers => _test.Chat.Servers;

    private AccountId Anna => _test.Chat.Anna;

    private AccountId Owner => _test.Chat.Owner;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Thumbnail_IsShownToMembersUntilItIsReplacedAndRemoved()
    {
        byte[] first = Pictures.Png(last: 1);
        await SetAsync(await _test.UploadThumbnailAsync(Owner, first));
        ulong old = await FindAsync(Anna);
        (byte[] content, HttpResponse response) = await _test.LoadThumbnailAsync(Anna, old);
        Assert.Equal(first, content);
        Assert.Equal("image/png", response.ContentType);
        LogEntry entry = (await Servers.ReadLogAsync())[0];
        Assert.Equal((LoggedAction.ChannelChanged, "general"), (entry.Action, entry.Subject));

        byte[] second = Pictures.Png(last: 2);
        await SetAsync(await _test.UploadThumbnailAsync(Owner, second));
        ulong current = await FindAsync(Anna);
        Assert.Equal(second, (await _test.LoadThumbnailAsync(Anna, current)).Content);
        Assert.Equal(ErrorCode.NotFound, await FailToLoadAsync(Anna, old));
        Assert.Equal(100, await _test.ReadStoredBytesAsync());

        await SetAsync(upload: 0);
        Assert.Equal(0ul, await FindAsync(Anna));
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(0, _test.CountFiles());
    }

    [Fact]
    public async Task Thumbnail_GoesWithItsChannel()
    {
        ulong channel = await Servers.CreateChannelAsync("news");
        await SetAsync(await _test.UploadThumbnailAsync(Owner, Pictures.Png()), channel);

        var delete = new DeleteChannelRequest { ChannelId = channel };
        await Servers.SucceedAsync(Owner, new Request { DeleteChannel = delete });

        Assert.Equal(0, await _test.Chat.CountAsync("channel_thumbnails"));
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
    }

    [Fact]
    public async Task ThumbnailOfAHiddenChannel_IsHiddenToo()
    {
        ulong hidden = await _test.Chat.CreateHiddenChannelAsync("secret");
        await SetAsync(await _test.UploadThumbnailAsync(Owner, Pictures.Png()), hidden);
        ulong thumbnail = await FindAsync(Owner, hidden);

        Assert.Equal(ErrorCode.NotFound, await FailToLoadAsync(Anna, thumbnail));
        Assert.Equal(Pictures.Png(), (await _test.LoadThumbnailAsync(Owner, thumbnail)).Content);
    }

    [Fact]
    public async Task Thumbnail_OfAnotherServer_IsNotFound()
    {
        await SetAsync(await _test.UploadThumbnailAsync(Owner, Pictures.Png()));
        ulong thumbnail = await FindAsync(Owner);
        ByteString inn = await Servers.CreateServerAsync(Anna, "Inn");

        Assert.Equal(ErrorCode.NotFound, await FailToLoadAsync(Anna, thumbnail, inn));
    }

    [Fact]
    public async Task Members_CannotUploadOne()
    {
        var start = new StartUploadRequest { IsChannelThumbnail = true, Name = "picture", Size = 100 };

        Assert.Equal(ErrorCode.NotAllowed, await Servers.FailAsync(Anna, new Request { StartUpload = start }));
    }

    [Theory]
    [InlineData(63, 64)]
    [InlineData(513, 512)]
    public async Task Thumbnail_WithTheWrongSize_IsRefused(int width, int height)
    {
        ulong upload = await _test.StartThumbnailAsync(Owner, size: 100);

        Assert.Equal(ErrorCode.WrongFileType, await FailToSendAsync(upload, Pictures.Png(width, height)));
        Assert.Equal(ErrorCode.NotFound, await FailToSetAsync(upload));
    }

    [Fact]
    public async Task Thumbnail_ThatIsNoPicture_IsRefused()
    {
        ulong upload = await _test.StartThumbnailAsync(Owner, size: 5);

        Assert.Equal(ErrorCode.WrongFileType, await FailToSendAsync(upload, "Hello"u8.ToArray()));
    }

    [Fact]
    public async Task Uploads_CannotBeUsedForSomethingElse()
    {
        ulong unfinished = await _test.StartThumbnailAsync(Owner, size: 100);
        ulong thumbnail = await _test.UploadThumbnailAsync(Owner, Pictures.Png());
        ulong file = await _test.UploadAsync(Owner, Pictures.Png(), "photo.png");
        ulong sticker = await Servers.AddUploadAsync(Owner, ItemKind.Sticker);
        var add = new AddItemRequest { UploadId = thumbnail, Name = "wave" };

        Assert.Equal(ErrorCode.UploadIncomplete, await FailToSetAsync(unfinished));
        Assert.Equal(ErrorCode.InvalidRequest, await FailToSetAsync(file));
        Assert.Equal(ErrorCode.InvalidRequest, await FailToSetAsync(sticker));
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Owner, _test.Write([thumbnail])));
        Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Owner, new Request { AddItem = add }));
    }

    [Fact]
    public async Task Upload_MustSayWhatItIsFor()
    {
        StartUploadRequest[] unclear =
        [
            new() { Name = "x", Size = 1 },
            new() { Name = "x", Size = 1, IsChannelThumbnail = true, ItemKind = ItemKind.Emoji },
            new() { Name = "x", Size = 1, IsChannelThumbnail = true, ChannelId = _test.Chat.Channel },
        ];

        foreach (StartUploadRequest start in unclear)
        {
            Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Owner, new Request { StartUpload = start }));
        }
    }

    private Task<Reply> SetAsync(ulong upload, ulong channel = 0)
    {
        return Servers.SucceedAsync(Owner, CreateSet(upload, channel));
    }

    private async Task<ErrorCode> FailToSendAsync(ulong upload, byte[] picture)
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(
            () => _test.SendPartAsync(Owner, upload, offset: 0, picture));
        return refusal.Error;
    }

    private Task<ErrorCode> FailToSetAsync(ulong upload)
    {
        return Servers.FailAsync(Owner, CreateSet(upload, channel: 0));
    }

    private Request CreateSet(ulong upload, ulong channel)
    {
        var set = new SetChannelThumbnailRequest
        {
            ChannelId = channel == 0 ? _test.Chat.Channel : channel,
            UploadId = upload,
        };
        return new Request { SetChannelThumbnail = set };
    }

    private async Task<ulong> FindAsync(AccountId reader, ulong channel = 0)
    {
        ulong id = channel == 0 ? _test.Chat.Channel : channel;
        return (await Servers.LoadAsync(reader)).Access.Channels.Single(one => one.ChannelId == id).ThumbnailId;
    }

    private async Task<ErrorCode> FailToLoadAsync(AccountId reader, ulong thumbnail, ByteString? server = null)
    {
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(
            () => _test.LoadThumbnailAsync(reader, thumbnail, server));
        return refusal.Error;
    }
}
