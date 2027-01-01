using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Tavrn.Testing;

namespace Tavrn.Node.Tests;

/// <summary>Writes settings files for Nodes that tests start.</summary>
internal static class TestSettings
{
    // Counts up, so that two tests never choose the same port. All numbers stay below the ports that Linux and Windows
    // hand out for outgoing connections, because any other connection could take one of those before the Node has
    // started. The beginning is random for test runs side by side.
    private static int s_lastPort = RandomNumberGenerator.GetInt32(20_000, 30_000);

    /// <summary>
    /// Writes a settings file with a port that is free right now, so tests can run side by side, and returns
    /// the port.
    /// </summary>
    public static int WriteWithFreePort(TemporaryFolder dataFolder)
    {
        return WriteWithFreePort(dataFolder.File("settings.json"));
    }

    /// <inheritdoc cref="WriteWithFreePort(TemporaryFolder)" />
    /// <param name="settingsFile">The file to write.</param>
    /// <param name="updateAddress">Where the Node looks for new versions. Otherwise it never looks.</param>
    public static int WriteWithFreePort(string settingsFile, Uri? updateAddress = null)
    {
        int port = ChooseFreePort();
        File.WriteAllText(settingsFile, $$"""{ "port": {{port}}, "updateAddress": "{{updateAddress}}" }""");
        return port;
    }

    private static int ChooseFreePort()
    {
        while (true)
        {
            int port = Interlocked.Increment(ref s_lastPort);
            using var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
                return port;
            }
            catch (SocketException)
            {
                // In use, so the next one is tried.
            }
        }
    }
}
