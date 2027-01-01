using System.Text.Json.Nodes;
using OtpNet;
using Tavrn.Client;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests;

/// <summary>The finished program with an own data folder, and a browser that talks to it.</summary>
internal sealed class RunningNode : IDisposable
{
    public const string Password = "correct horse battery";

    private readonly TemporaryFolder _temporary = new();
    private NodeProgram? _program;

    /// <summary>
    /// Leaves cookies to the tests. Without the proxy setting, a proxy set on the machine would be asked for the
    /// local address.
    /// </summary>
    public HttpClient Browser { get; } = new(new SocketsHttpHandler { UseProxy = false, UseCookies = false });

    /// <summary>Where the Node keeps everything.</summary>
    public string FolderPath => _temporary.Path;

    /// <summary>Where apps connect.</summary>
    public NodeAddress Address { get; private set; } = new("127.0.0.1", 0);

    /// <summary>The finished program itself, to stop it.</summary>
    public NodeProgram Program => _program!;

    public async Task StartAsync(CancellationToken cancellationToken, Uri? updateAddress = null)
    {
        int port = TestSettings.WriteWithFreePort(_temporary.File("settings.json"), updateAddress);
        Browser.BaseAddress = new Uri($"http://127.0.0.1:{port}");
        Address = new NodeAddress("127.0.0.1", port);
        _program = NodeProgram.Start(_temporary.Path);
        await _program.WaitForLogAsync("NodeStarted", cancellationToken);
    }

    /// <summary>
    /// Sets the Node up with open sign-up and approval. Returns the backup codes of "Robin", its first Node Admin.
    /// </summary>
    public async Task<string[]> SetUpAsync(CancellationToken cancellationToken)
    {
        var request = new JsonObject
        {
            ["setupCode"] = await File.ReadAllTextAsync(_temporary.File("setup-code.txt"), cancellationToken),
            ["nodeName"] = "Robin's Node",
            ["serverName"] = "Tavern",
            ["username"] = "Robin",
            ["password"] = Password,
            ["recoveryPassword"] = "another long password",
            ["legal"] = new JsonObject
            {
                ["operatorName"] = "Example Group",
                ["postalAddress"] = "Street 1",
                ["email"] = "mail@example.org",
                ["morePrivacy"] = "",
                ["rules"] = "Be kind.",
            },
            ["signUp"] = new JsonObject { ["mode"] = "open", ["needsApproval"] = true, ["minimumAge"] = 16 },
        };

        JsonNode prepared = await SendAsync("/setup/api/authenticator", request, cancellationToken);
        request["authenticatorCode"] = ComputeCode(prepared);
        await SendAsync("/setup/api/confirm-authenticator", request, cancellationToken);
        JsonNode completed = await SendAsync("/setup/api/complete", request, cancellationToken);
        return [.. completed["backupCodes"]!.AsArray().Select(code => (string)code!)];
    }

    /// <summary>Signs up without an invitation and returns the backup codes. The account waits for approval.</summary>
    public async Task<string[]> SignUpAsync(string username, CancellationToken cancellationToken)
    {
        var request = new JsonObject { ["inviteCode"] = "", ["username"] = username };
        JsonNode prepared = await SendAsync("/sign-up/api/authenticator", request, cancellationToken);
        request["password"] = Password;
        request["confirmsAge"] = true;
        request["acceptsRules"] = true;
        request["acceptsServerRules"] = false;
        request["ticket"] = (string)prepared["ticket"]!;
        request["authenticatorCode"] = ComputeCode(prepared["authenticator"]!);

        JsonNode completed = await SendAsync("/sign-up/api/complete", request, cancellationToken);
        Assert.True((bool)completed["isWaiting"]!);
        return [.. completed["backupCodes"]!.AsArray().Select(code => (string)code!)];
    }

    /// <summary>Sets a new password and authenticator after a reset, and returns the new backup codes.</summary>
    public async Task<string[]> ChooseNewLoginAsync(
        string resetCode,
        string password,
        CancellationToken cancellationToken)
    {
        var request = new JsonObject { ["resetCode"] = resetCode };
        await SendAsync("/reset/api/start", request, cancellationToken);
        JsonNode prepared = await SendAsync("/reset/api/authenticator", request, cancellationToken);
        request["password"] = password;
        request["ticket"] = (string)prepared["ticket"]!;
        request["authenticatorCode"] = ComputeCode(prepared["authenticator"]!);

        JsonNode completed = await SendAsync("/reset/api/complete", request, cancellationToken);
        return [.. completed["backupCodes"]!.AsArray().Select(code => (string)code!)];
    }

    /// <summary>Sends a request that must succeed.</summary>
    public async Task<JsonNode> SendAsync(string path, JsonObject request, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await Browser.PostAsJsonAsync(path, request, cancellationToken);
        string text = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.IsSuccessStatusCode, text);
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    /// <summary>Starts the program again after it has ended, with the same data and port.</summary>
    public async Task RestartAsync(CancellationToken cancellationToken)
    {
        _program!.Dispose();
        _program = NodeProgram.Start(_temporary.Path);
        await _program.WaitForLogAsync("INFO NodeStarted", cancellationToken, times: 2);
    }

    /// <summary>Opens the encrypted way that apps use.</summary>
    public async Task<NodeChannel> OpenChannelAsync(CancellationToken cancellationToken)
    {
        return new NodeChannel(Address, await NodeChannel.ReadKeyAsync(Address, cancellationToken));
    }

    public string ReadLog()
    {
        return _program!.ReadLog();
    }

    public void Dispose()
    {
        _program?.Dispose();
        Browser.Dispose();
        _temporary.Dispose();
    }

    private static string ComputeCode(JsonNode authenticator)
    {
        return new Totp(Base32Encoding.ToBytes((string)authenticator["secret"]!)).ComputeTotp();
    }
}
