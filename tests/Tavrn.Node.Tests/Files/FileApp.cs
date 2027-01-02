using System.Globalization;
using Google.Protobuf;
using Tavrn.Client;
using Tavrn.Node.Tests.Gateway;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Files;

/// <summary>A real app of someone on a running Node, which sends and loads files.</summary>
internal sealed class FileApp : IDisposable
{
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
    private readonly TestListener _listener = new();
    private NodeClient _client = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public NodeChannel Channel { get; private set; } = null!;

    public string SessionKey { get; private set; } = "";

    /// <summary>The first Server of the account.</summary>
    public ServerId Server { get; private set; }

    /// <summary>The channel "general" there.</summary>
    public ulong General { get; private set; }

    public async Task LogInAsync(RunningNode node, string username, string code)
    {
        Channel = await node.OpenChannelAsync(TestEnd);
        LoginAnswer answer = await NodeLogin.LogInAsync(Channel, username, RunningNode.Password, code, "Test", TestEnd);
        SessionKey = answer.SessionKey!;
        _client = new NodeClient(Channel, SessionKey, seenEvents: null, _listener);
        _ = _client.RunAsync(_stop.Token);
        NodeHello hello = await _listener.Hellos.ReceiveAsync(TestEnd);
        Assert.True(ServerId.TryRead(hello.Servers[0].Server.ServerId.Span, out ServerId server));
        Server = server;
        LoadedServer loaded = (await AskAsync(new Request { LoadServer = new LoadServerRequest() })).LoadedServer;
        General = loaded.Access.Channels.Single(channel => channel.Name == "general").ChannelId;
    }

    public async Task<Reply> AskAsync(Request request)
    {
        request.ServerId = ByteString.CopyFrom(Server.ToByteArray());
        Reply reply = await _client.ChangeAsync(request, TestEnd);
        Assert.Equal(ErrorCode.Unspecified, reply.Error);
        return reply;
    }

    /// <summary>Announces a file for the channel "general".</summary>
    public async Task<ulong> StartAsync(long size)
    {
        var start = new StartUploadRequest { ChannelId = General, Name = "file.bin", Size = (ulong)size };
        return (await AskAsync(new Request { StartUpload = start })).CreatedId;
    }

    public Task<ErrorCode> UploadAsync(ulong upload, Stream content)
    {
        return NodeFiles.UploadAsync(Channel, SessionKey, Server, upload, content, TestEnd);
    }

    /// <summary>Uploads a file and sends it in a message.</summary>
    /// <returns>The ID of the file.</returns>
    public async Task<ulong> SendAsync(byte[] content)
    {
        ulong upload = await StartAsync(content.Length);
        Assert.Equal(ErrorCode.Unspecified, await UploadAsync(upload, new MemoryStream(content)));
        var send = new SendMessageRequest { ChannelId = General, UploadIds = { upload } };
        await AskAsync(new Request { SendMessage = send });
        return upload;
    }

    public async Task<byte[]> LoadAsync(ulong file, long offset = 0)
    {
        using var target = new MemoryStream();
        ErrorCode error = await NodeFiles.DownloadAsync(
            Channel,
            SessionKey,
            FileRules.PathOf(Server, file),
            target,
            offset,
            TestEnd);
        Assert.Equal(ErrorCode.Unspecified, error);
        return target.ToArray();
    }

    /// <summary>Creates a part of an upload the way another program could send it.</summary>
    public HttpRequestMessage CreatePart(ulong upload, long offset, byte[] content)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, FileRules.PathOf(Server, upload))
        {
            Content = new ByteArrayContent(content),
        };
        request.Headers.Add("Authorization", $"Bearer {SessionKey}");
        request.Headers.Add(FileRules.OffsetHeader, offset.ToString(CultureInfo.InvariantCulture));
        return request;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        Channel?.Dispose();
    }
}
