using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Tavrn.Client;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

/// <summary>Sends files to the finished program and back, over real connections.</summary>
public sealed class FileClientTests : IAsyncLifetime
{
    private readonly RunningNode _node = new();
    private readonly FileApp _robin = new();
    private readonly byte[] _content = RandomNumberGenerator.GetBytes(3_000_000);
    private string[] _codes = [];

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
        _codes = await _node.SetUpAsync(TestEnd);
        await _robin.LogInAsync(_node, "Robin", _codes[0]);
    }

    public ValueTask DisposeAsync()
    {
        _robin.Dispose();
        _node.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task File_ArrivesAndCanBeLoadedInParts()
    {
        ulong file = await _robin.SendAsync(_content);

        Assert.Equal(_content, await _robin.LoadAsync(file));
        Assert.Equal(_content[2_999_990..], await _robin.LoadAsync(file, offset: 2_999_990));
        string[] stored = Directory.GetFiles(
            Path.Combine(_node.FolderPath, "files"),
            "*",
            SearchOption.AllDirectories);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(_content)), Path.GetFileName(Assert.Single(stored)));
    }

    [Fact]
    public async Task BrokenUpload_ContinuesWhereItStopped()
    {
        ulong upload = await _robin.StartAsync(_content.Length);
        var source = new BreakingStream(_content, breakAt: 2_000_000, () => ReadArrived(upload) > 0);

        Assert.Equal(ErrorCode.Unspecified, await _robin.UploadAsync(upload, source));

        Assert.True(source.LastStart > 0, "It should not have started from the beginning.");
        var send = new SendMessageRequest { ChannelId = _robin.General, UploadIds = { upload } };
        await _robin.AskAsync(new Request { SendMessage = send });
        Assert.Equal(_content, await _robin.LoadAsync(upload));
    }

    [Fact]
    public async Task Part_ThatIsWrong_GetsTheRightStatus()
    {
        ulong upload = await _robin.StartAsync(size: 100);

        using HttpResponseMessage conflict = await SendAsync(_robin.CreatePart(upload, offset: 5, new byte[10]));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("0", Assert.Single(conflict.Headers.GetValues(FileRules.OffsetHeader)));

        using HttpResponseMessage tooLong = await SendAsync(_robin.CreatePart(upload, offset: 0, new byte[101]));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLong.StatusCode);
        Assert.Equal(ErrorCode.FileTooLarge, await ReadErrorAsync(tooLong));

        using HttpRequestMessage withoutOffset = _robin.CreatePart(upload, offset: 0, new byte[1]);
        withoutOffset.Headers.Remove(FileRules.OffsetHeader);
        using HttpResponseMessage invalid = await SendAsync(withoutOffset);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using HttpResponseMessage unknown = await SendAsync(_robin.CreatePart(upload + 1, offset: 0, new byte[1]));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        using HttpRequestMessage chunked = _robin.CreatePart(upload, offset: 0, new byte[200]);
        chunked.Headers.TransferEncodingChunked = true;
        using HttpResponseMessage cut = await SendAsync(chunked);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, cut.StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("PATCH")]
    public async Task Strangers_GetNothing(string method)
    {
        ulong file = await _robin.SendAsync([1, 2, 3]);
        using var request = new HttpRequestMessage(new HttpMethod(method), FileRules.PathOf(_robin.Server, file));

        using HttpResponseMessage response = await SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Download_IsNotRepeatedIfTheBrowserHasItAlready()
    {
        ulong file = await _robin.SendAsync([1, 2, 3]);
        using HttpRequestMessage first = CreateDownload(file);
        using HttpResponseMessage loaded = await SendAsync(first);
        using HttpRequestMessage second = CreateDownload(file);
        second.Headers.IfNoneMatch.Add(loaded.Headers.ETag!);

        using HttpResponseMessage unchanged = await SendAsync(second);

        Assert.Equal(HttpStatusCode.OK, loaded.StatusCode);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
    }

    [Theory]
    [InlineData("x/1")]
    [InlineData("SERVER/-1")]
    [InlineData("SERVER/..%2F..%2Ftavrn.db")]
    [InlineData("SERVER/items/99999999999999999999999")]
    public async Task StrangeAddresses_LeadNowhere(string path)
    {
        string address = "/files/" + path.Replace("SERVER", _robin.Server.ToString(), StringComparison.Ordinal);
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _robin.SessionKey);

        using HttpResponseMessage response = await SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ServerExport_IsAZipFileForItsAdminWithACode()
    {
        ulong file = await _robin.SendAsync(_content);
        using var target = new MemoryStream();

        ErrorCode wrong = await ExportAsync("000000", target);
        ErrorCode right = await ExportAsync(_codes[1], target);

        Assert.Equal((ErrorCode.WrongCode, ErrorCode.Unspecified), (wrong, right));
        using var archive = new ZipArchive(target);
        ZipArchiveEntry entry =
            archive.GetEntry(string.Create(CultureInfo.InvariantCulture, $"files/{file}.bin"))!;
        using Stream stored = entry.Open();
        Assert.Equal(SHA256.HashData(_content), await SHA256.HashDataAsync(stored, TestEnd));
        using Stream data = archive.GetEntry("data.json")!.Open();
        Assert.Equal("Tavern", (string)JsonNode.Parse(data)!["server"]![0]!["name"]!);
    }

    private long ReadArrived(ulong upload)
    {
        string name = upload.ToString(CultureInfo.InvariantCulture);
        return new FileInfo(Path.Combine(_node.FolderPath, "files", "uploads", name)) is { Exists: true } file
            ? file.Length
            : 0;
    }

    private Task<ErrorCode> ExportAsync(string code, Stream target)
    {
        return NodeFiles.ExportServerAsync(
            _robin.Channel,
            _robin.SessionKey,
            _robin.Server,
            code,
            target,
            TestEnd);
    }

    private static async Task<ErrorCode> ReadErrorAsync(HttpResponseMessage response)
    {
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestEnd))!;
        return (ErrorCode)(int)answer["errorCode"]!;
    }

    private HttpRequestMessage CreateDownload(ulong file)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, FileRules.PathOf(_robin.Server, file));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _robin.SessionKey);
        return request;
    }

    private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        return _node.Browser.SendAsync(request, TestEnd);
    }
}
