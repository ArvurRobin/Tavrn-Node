using System.Net.Sockets;
using System.Text;
using Xunit;

namespace Tavrn.Server.Tests;

/// <summary>Tests the whole program from the outside: starting, stopping and being ended by force.</summary>
public sealed class ServerProgramTests : IDisposable
{
    private readonly TemporaryFolder _temporary = new();

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Fact]
    public async Task Start_WithSenselessArguments_ExplainsTheUsageAndFails()
    {
        using ServerProgram server = ServerProgram.StartWithArguments(_temporary.Path, ["--nonsense"]);

        string errors = await server.ReadErrorOutputAsync(TestContext.Current.CancellationToken);
        int exitCode = await server.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Failure, exitCode);
        Assert.Contains("Usage:", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskedToStop_SavesEverythingAndEndsWithSuccess()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no stop signal that a test can send. Stopping the Windows service is tested by hand.");
        }

        using ServerProgram server = ServerProgram.Start(_temporary.Path);
        await server.WaitForLogAsync("ServerStarted", TestContext.Current.CancellationToken);

        server.AskToStop();
        int exitCode = await server.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.EndsWith("INFO ServerStopped Stopped.", server.ReadLog().TrimEnd(), StringComparison.Ordinal);
        Assert.False(File.Exists(_temporary.File("tavrn.db-wal")), "A clean stop leaves only the database file.");
    }

    [Fact]
    public async Task EndedByForce_StartsAgainWithItsData()
    {
        using (ServerProgram first = ServerProgram.Start(_temporary.Path))
        {
            await first.WaitForLogAsync("ServerStarted", TestContext.Current.CancellationToken);
            first.Kill();
            await first.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        using ServerProgram second = ServerProgram.Start(_temporary.Path);
        string log = await second.WaitForLogAsync("INFO ServerStarted", TestContext.Current.CancellationToken, times: 2);

        Assert.Equal(2, log.Split("DatabaseOpened Database is open at schema version 1.").Length - 1);
    }

    [Fact]
    public async Task AsLinuxService_TellsTheSystemWhenItIsReadyAndWhenItStops()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("systemd exists only on Linux.");
        }

        // systemd gives a service the address of a socket and waits there for its messages. The test plays systemd.
        string socketPath = _temporary.File("notify.socket");
        using var systemd = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
        systemd.Bind(new UnixDomainSocketEndPoint(socketPath));
        var environment = new Dictionary<string, string> { ["NOTIFY_SOCKET"] = socketPath };

        using ServerProgram server = ServerProgram.Start(_temporary.File("data"), environment);
        string ready = await ReceiveAsync(systemd);
        server.AskToStop();
        string stopping = await ReceiveAsync(systemd);
        int exitCode = await server.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Contains("READY=1", ready, StringComparison.Ordinal);
        Assert.Contains("STOPPING=1", stopping, StringComparison.Ordinal);
        Assert.Equal(ExitCode.Success, exitCode);
    }

    private static async Task<string> ReceiveAsync(Socket socket)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        byte[] buffer = new byte[256];
        int length = await socket.ReceiveAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer, 0, length);
    }
}
