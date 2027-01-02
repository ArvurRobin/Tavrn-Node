using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

/// <summary>Files in messages: who can send them, who can load them, and when they are gone.</summary>
public sealed class FileMessageTests : IAsyncLifetime
{
    private readonly TestFiles _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestServers Servers => _test.Chat.Servers;

    private AccountId Anna => _test.Chat.Anna;

    private AccountId Ben => _test.Chat.Ben;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Message_ShowsItsFilesInOrderAndNeedsNoText()
    {
        ulong picture = await _test.UploadAsync(Anna, Pictures.Png(320, 240), "photo.png");
        ulong notes = await _test.UploadAsync(Anna, "Hello"u8.ToArray(), "notes.txt");
        ulong message = await _test.SendAsync(Anna, notes, picture);

        Message seen = await _test.Chat.ReadAsync(Ben, message);

        Assert.Equal("", seen.Text);
        Assert.Equal(["notes.txt", "photo.png"], seen.Attachments.Select(file => file.Name));
        Assert.Equal([5ul, 100ul], seen.Attachments.Select(file => file.Size));
        Assert.Equal("application/octet-stream", seen.Attachments[0].MediaType);
        Assert.Equal(("image/png", 320u, 240u), Describe(seen.Attachments[1]));
        Assert.Equal(picture, seen.Attachments[1].FileId);
    }

    [Fact]
    public async Task Message_WithoutTextAndFiles_IsRefused()
    {
        Assert.Equal(ErrorCode.InvalidText, await Servers.FailAsync(Anna, _test.Write([])));
    }

    [Fact]
    public async Task Edit_CanRemoveTheTextOnlyIfFilesRemain()
    {
        ulong file = await _test.UploadAsync(Anna, [1]);
        ulong withFile = (await Servers.SucceedAsync(Anna, _test.Write([file], "Look"))).CreatedId;
        ulong withoutFile = await _test.Chat.SendAsync(Anna, "Look");

        Assert.Equal(ErrorCode.Unspecified, (await _test.Chat.EditAsync(Anna, withFile, "")).Error);
        Assert.Equal(ErrorCode.InvalidText, (await _test.Chat.EditAsync(Anna, withoutFile, "")).Error);
        Assert.Single((await _test.Chat.ReadAsync(Ben, withFile)).Attachments);
    }

    [Fact]
    public async Task Message_WithUnfinishedForeignOrRepeatedFiles_IsRefused()
    {
        ulong unfinished = await _test.StartAsync(Anna, size: 10);
        ulong foreign = await _test.UploadAsync(Ben, [1]);
        ulong own = await _test.UploadAsync(Anna, [2]);
        ulong elsewhere = await _test.UploadAsync(Anna, [3], channel: await Servers.CreateChannelAsync("games"));

        Assert.Equal(ErrorCode.UploadIncomplete, await Servers.FailAsync(Anna, _test.Write([unfinished])));
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Anna, _test.Write([foreign])));
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Anna, _test.Write([elsewhere])));
        Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Anna, _test.Write([own, own])));

        await _test.SendAsync(Anna, own);
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Anna, _test.Write([own])));
    }

    [Fact]
    public async Task Message_WithTenFiles_IsRefused()
    {
        var files = new List<ulong>();
        for (int i = 0; i < 10; i++)
        {
            files.Add(await _test.UploadAsync(Anna, [(byte)i]));
        }

        Assert.Equal(ErrorCode.TooMany, await Servers.FailAsync(Anna, _test.Write([.. files])));
        ulong message = await _test.SendAsync(Anna, [.. files.Take(9)]);
        Assert.Equal(9, (await _test.Chat.ReadAsync(Ben, message)).Attachments.Count);
    }

    [Fact]
    public async Task Message_WhenSendingFilesIsNoLongerAllowed_IsRefused()
    {
        ulong file = await _test.UploadAsync(Anna, [1]);
        await SetFileLevelAsync(PermissionLevels.FilesDownload);

        Assert.Equal(ErrorCode.NotAllowed, await Servers.FailAsync(Anna, _test.Write([file], "Look")));
    }

    [Fact]
    public async Task Download_SaysWhatTheFileIs()
    {
        ulong picture = await _test.UploadAsync(Anna, Pictures.Png(), "photo.png");
        ulong page = await _test.UploadAsync(Anna, "<script>alert(1)</script>"u8.ToArray(), "Grüße.html");
        await _test.SendAsync(Anna, picture, page);

        (byte[] content, HttpResponse shown) = await _test.LoadAsync(Ben, picture);
        (_, HttpResponse saved) = await _test.LoadAsync(Ben, page);

        Assert.Equal(Pictures.Png(), content);
        Assert.Equal("image/png", shown.ContentType);
        Assert.StartsWith("inline", shown.Headers.ContentDisposition.ToString(), StringComparison.Ordinal);
        Assert.Equal("private, no-cache", shown.Headers.CacheControl);

        // A page of a stranger must never run on the address of the Node.
        Assert.Equal("application/octet-stream", saved.ContentType);
        Assert.StartsWith("attachment", saved.Headers.ContentDisposition.ToString(), StringComparison.Ordinal);
        Assert.Contains("Gr%C3%BC%C3%9Fe.html", saved.Headers.ContentDisposition.ToString(), StringComparison.Ordinal);
        Assert.Equal("nosniff", saved.Headers.XContentTypeOptions);
        Assert.Contains("sandbox", saved.Headers.ContentSecurityPolicy.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Download_NeedsTheRightToReadAndToLoad()
    {
        ulong file = await _test.UploadAsync(Anna, [1]);

        // Nobody can load it before it is sent, not even by guessing.
        Assert.Equal(ErrorCode.NotFound, await _test.FailToLoadAsync(Ben, file));
        await _test.SendAsync(Anna, file);
        await _test.LoadAsync(Ben, file);

        await SetFileLevelAsync(level: 0);
        Assert.Equal(ErrorCode.NotAllowed, await _test.FailToLoadAsync(Ben, file));
        await _test.LoadAsync(_test.Chat.Owner, file);

        await SetLevelAsync(Permission.Messages, level: 0);
        Assert.Equal(ErrorCode.NotFound, await _test.FailToLoadAsync(Ben, file));
    }

    [Fact]
    public async Task Download_ThroughAnotherServerOrByAStranger_FindsNothing()
    {
        ulong file = await _test.UploadAsync(Anna, [1]);
        await _test.SendAsync(Anna, file);
        ByteString inn = await Servers.CreateServerAsync(Anna, "Inn");
        AccountId stranger = await _test.Accounts.SignUpAsync("Stranger", TestEnd);

        Assert.Equal(ErrorCode.NotFound, await _test.FailToLoadAsync(Anna, file, inn));
        Assert.Equal(ErrorCode.NotFound, await _test.FailToLoadAsync(stranger, file));
    }

    [Fact]
    public async Task DeletedMessage_TakesItsFilesAlong()
    {
        ulong file = await _test.UploadAsync(Anna, [1]);
        ulong message = await _test.SendAsync(Anna, file);

        await _test.Chat.DeleteAsync(Anna, message);

        Assert.Empty((await _test.Chat.ReadAsync(Ben, message)).Attachments);
        Assert.Equal(ErrorCode.NotFound, await _test.FailToLoadAsync(Ben, file));
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(0, _test.CountFiles());
    }

    private static (string MediaType, uint Width, uint Height) Describe(Attachment file)
    {
        return (file.MediaType, file.Width, file.Height);
    }

    private Task SetFileLevelAsync(int level)
    {
        return SetLevelAsync(Permission.Files, level);
    }

    private async Task SetLevelAsync(Permission permission, int level)
    {
        var rule = new ChannelRule
        {
            RoleId = await Servers.FindRoleAsync(RoleKind.User),
            Levels = { TestServers.Level(permission, level) },
        };
        await Servers.SetRuleAsync(_test.Chat.Channel, rule);
    }
}
