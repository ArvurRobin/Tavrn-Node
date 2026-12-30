using System.Net;
using System.Net.Sockets;

namespace Tavrn.Server.Tests;

/// <summary>An empty folder that is deleted when the test ends.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public TemporaryFolder()
    {
        Path = Directory.CreateTempSubdirectory("tavrn-test-").FullName;
    }

    public string Path { get; }

    public string File(string name)
    {
        return System.IO.Path.Combine(Path, name);
    }

    /// <summary>
    /// Writes a settings file with a port that is free right now, so tests can run side by side, and returns
    /// the port.
    /// </summary>
    public int WriteSettingsWithFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        System.IO.File.WriteAllText(File("settings.json"), $$"""{ "port": {{port}} }""");
        return port;
    }

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
