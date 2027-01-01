using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Google.Protobuf;
using Tavrn.Client;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.TestClient;

/// <summary>
/// A small console program that acts as an app until the real apps exist. It shows the events of a Node and sends
/// requests.
/// </summary>
internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;

    private static async Task<int> Main(string[] arguments)
    {
        StartOptions? options = StartOptions.Parse(arguments);
        if (options is null)
        {
            Console.Error.WriteLine(StartOptions.Usage);
            return Failure;
        }

        try
        {
            return await RunAsync(options);
        }
        catch (Exception error) when (error is SocketException
            or IOException
            or AuthenticationException
            or HttpRequestException
            or JsonException
            or OperationCanceledException)
        {
            Console.Error.WriteLine($"It did not work: {error.Message}");
            return Failure;
        }
    }

    private static async Task<int> RunAsync(StartOptions options)
    {
        var file = new ProfileFile(options.ProfilePath);
        Profile profile = file.Read();

        if (await FindKeyAsync(options.Address, profile, file) is not KeyFingerprint key)
        {
            return Failure;
        }

        using var channel = new NodeChannel(options.Address, key);
        try
        {
            if (profile.SessionKey is null && !await LogInAsync(channel, profile, file))
            {
                return Failure;
            }
        }
        catch (HttpRequestException) when (channel.HasWrongKey)
        {
            Explain(ClientEnd.WrongKey);
            return Failure;
        }

        return await StayConnectedAsync(channel, profile, file);
    }

    /// <summary>Returns the remembered key, or lets the user confirm the one the Node shows.</summary>
    private static async Task<KeyFingerprint?> FindKeyAsync(NodeAddress address, Profile profile, ProfileFile file)
    {
        if (KeyFingerprint.TryParse(profile.NodeKey, out KeyFingerprint? remembered))
        {
            return remembered;
        }

        KeyFingerprint shown = await NodeChannel.ReadKeyAsync(address, CancellationToken.None);
        Console.WriteLine($"The Node at {address} shows a key with this fingerprint:");
        Console.WriteLine(shown);
        Console.WriteLine("Compare it with the line KeyInUse in the log of the Node. If they differ, stop here.");
        if (!Terminal.Ask("Is it the same? (yes/no)").Trim().Equals("yes", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        profile.NodeKey = shown.Text;
        file.Save(profile);
        return shown;
    }

    private static async Task<bool> LogInAsync(NodeChannel channel, Profile profile, ProfileFile file)
    {
        string username = Terminal.Ask("Username");
        string password = Terminal.AskSecretly("Password");
        string code = Terminal.Ask("Code from the authenticator app, or a backup code");
        LoginAnswer answer = await NodeLogin.LogInAsync(
            channel,
            username,
            password,
            code,
            $"Test client on {Environment.OSVersion.Platform}",
            CancellationToken.None);
        if (answer.SessionKey is null)
        {
            string wait = answer.WaitSeconds > 0 ? $" Wait {answer.WaitSeconds} seconds." : "";
            Console.WriteLine($"The Node refused the login: {answer.Error}.{wait} {answer.Reason}".TrimEnd());
            return false;
        }

        profile.SessionKey = answer.SessionKey;
        profile.EventLogId = null;
        file.Save(profile);
        return true;
    }

    private static async Task<int> StayConnectedAsync(NodeChannel channel, Profile profile, ProfileFile file)
    {
        SeenEvents? seen = profile.EventLogId is null
            ? null
            : new SeenEvents { LogId = ByteString.CopyFrom(profile.EventLogId), LastEventId = profile.LastEventId };
        var servers = new JoinedServers();
        var client = new NodeClient(channel, profile.SessionKey!, seen, new EventPrinter(servers));
        using var stop = new CancellationTokenSource();

        Task<ClientEnd> connected = client.RunAsync(stop.Token);
        var loop = new CommandLoop(channel, client, new ServerCommands(client, servers), profile.SessionKey!);
        Task commands = loop.RunAsync(stop.Token);
        await Task.WhenAny(connected, commands);
        await stop.CancelAsync();

        ClientEnd? end = await FinishAsync(connected, commands);
        profile.EventLogId = client.SeenEvents?.LogId.ToByteArray();
        profile.LastEventId = client.SeenEvents?.LastEventId ?? 0;
        if (end == ClientEnd.SessionEnded)
        {
            profile.SessionKey = null;
        }

        file.Save(profile);
        if (end is ClientEnd reason)
        {
            Explain(reason);
        }

        return end is null or ClientEnd.SessionEnded ? Success : Failure;
    }

    /// <summary>Waits until both have stopped.</summary>
    /// <returns>Why the client ended by itself, or nothing if the user wanted to stop.</returns>
    private static async Task<ClientEnd?> FinishAsync(Task<ClientEnd> connected, Task commands)
    {
        ClientEnd? end = null;
        try
        {
            end = await connected;
        }
        catch (OperationCanceledException)
        {
            // The user wanted to stop.
        }

        try
        {
            await commands;
        }
        catch (OperationCanceledException)
        {
            // The client ended by itself.
        }

        return end;
    }

    private static void Explain(ClientEnd end)
    {
        Console.WriteLine(end switch
        {
            ClientEnd.SessionEnded => "This device is logged out. Start again to log in.",
            ClientEnd.AppOutdated => "This test client is too old for the Node.",
            ClientEnd.NodeOutdated => "The Node is too old for this test client.",
            ClientEnd.WrongKey => "The Node now has another key than before. Either it was set up anew, or someone is "
                + "in between. Nothing was sent. Delete the profile file only if you know that it "
                + "was set up anew.",
            _ => end.ToString(),
        });
    }
}
