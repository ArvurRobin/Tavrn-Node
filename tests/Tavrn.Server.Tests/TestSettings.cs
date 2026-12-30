using System.Net;
using System.Net.Sockets;
using Tavrn.Testing;

namespace Tavrn.Server.Tests;

/// <summary>Writes settings files for Servers that tests start.</summary>
internal static class TestSettings
{
    /// <summary>
    /// Writes a settings file with a port that is free right now, so tests can run side by side, and returns
    /// the port.
    /// </summary>
    public static int WriteWithFreePort(TemporaryFolder dataFolder)
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        File.WriteAllText(dataFolder.File("settings.json"), $$"""{ "port": {{port}} }""");
        return port;
    }
}
