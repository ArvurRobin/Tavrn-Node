using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Tavrn.Node.Tests.Mail;

/// <summary>A tiny mail server on this machine that keeps what it receives, for the tests to read.</summary>
internal sealed partial class TestMailServer : IAsyncDisposable
{
    public const string Username = "node";
    public const string Password = "mail password ä";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<string> _messages = new();
    private readonly ConcurrentQueue<string> _commands = new();
    private readonly Task _work;

    public TestMailServer()
    {
        _listener.Start();
        _work = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Encrypts from the start, with a certificate that nobody trusts.</summary>
    public bool HasOwnCertificate { get; init; }

    /// <summary>The recipients it refuses contain this word.</summary>
    public string RefusedRecipient { get; init; } = "nobody";

    /// <summary>All emails as they arrived, the newest last.</summary>
    public IReadOnlyList<string> Messages => [.. _messages];

    /// <summary>Everything else that the Node has said.</summary>
    public IReadOnlyList<string> Commands => [.. _commands];

    /// <summary>Returns the code from the newest email.</summary>
    public string FindCode()
    {
        Match match = CodePattern.Match(Messages[^1]);
        Assert.True(match.Success, Messages[^1]);
        return match.Value;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();

        // The loop must end first. Otherwise it could wait for a connection on a listener that is already closed.
        await _work;
        _listener.Dispose();
        _stop.Dispose();
    }

    [GeneratedRegex("[0-9A-Z]{4}(-[0-9A-Z]{4}){3}")]
    private static partial Regex CodePattern { get; }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                await ServeAsync(client);
            }
            catch (Exception error) when (error is OperationCanceledException
                or IOException
                or SocketException
                or System.Security.Authentication.AuthenticationException)
            {
                // The Node has hung up, or the test is over.
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        Stream stream = client.GetStream();
        if (HasOwnCertificate)
        {
            var encrypted = new SslStream(stream);
            using X509Certificate2 certificate = CreateCertificate();
            var options = new SslServerAuthenticationOptions { ServerCertificate = certificate };
            await encrypted.AuthenticateAsServerAsync(options, _stop.Token);
            stream = encrypted;
        }

        await using (stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.NewLine = "\r\n";
            writer.AutoFlush = true;
            await TalkAsync(reader, writer);
        }
    }

    private async Task TalkAsync(StreamReader reader, StreamWriter writer)
    {
        await writer.WriteLineAsync("220 test");
        while (await reader.ReadLineAsync(_stop.Token) is string command)
        {
            _commands.Enqueue(command);
            string answer = command.Split(' ', ':')[0].ToUpperInvariant() switch
            {
                "EHLO" => "250-test\r\n250 AUTH PLAIN",
                "AUTH" => IsRightLogin(command) ? "235 ok" : "535 wrong",
                "RCPT" when command.Contains(RefusedRecipient, StringComparison.Ordinal) => "550 unknown",
                "DATA" => "354 go on",
                "QUIT" => "221 bye",
                _ => "250 ok",
            };
            await writer.WriteLineAsync(answer);
            if (command == "DATA")
            {
                _messages.Enqueue(await ReadMessageAsync(reader));
                await writer.WriteLineAsync("250 ok");
            }
        }
    }

    private async Task<string> ReadMessageAsync(StreamReader reader)
    {
        var message = new StringBuilder();
        while (await reader.ReadLineAsync(_stop.Token) is string line && line != ".")
        {
            message.AppendLine(line);
        }

        return message.ToString();
    }

    private static bool IsRightLogin(string command)
    {
        string expected = Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{Username}\0{Password}"));
        return command == "AUTH PLAIN " + expected;
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        using X509Certificate2 certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));

        // Windows can only use the key for a connection after this detour.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
    }
}
