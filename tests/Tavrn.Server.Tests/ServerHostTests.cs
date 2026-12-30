using System.Net;
using System.Net.Sockets;
using Tavrn.Hosting.Storage;
using Xunit;

namespace Tavrn.Server.Tests;

public sealed class ServerHostTests : IDisposable
{
    private readonly TemporaryFolder _temporary = new();

    public void Dispose()
    {
        _temporary.Dispose();
    }

    [Fact]
    public async Task Run_LogsStartAndStopAndLeavesACleanDatabase()
    {
        _temporary.WriteSettingsWithFreePort();
        using var stop = new CancellationTokenSource();
        Task<int> run = ServerHost.RunAsync(new StartOptions(_temporary.Path), stop.Token);

        string started = await WaitForLogAsync("ServerStarted");
        await stop.CancelAsync();
        int exitCode = await run;

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Contains("INFO ServerStarting Starting version 0.1.0", started, StringComparison.Ordinal);
        Assert.EndsWith("INFO ServerStopped Stopped.", ReadLog().TrimEnd(), StringComparison.Ordinal);
        Assert.Contains("INFO DatabaseOpened Database is open at schema version 1.", started, StringComparison.Ordinal);
        Assert.True(File.Exists(_temporary.File("tavrn.db")));
        Assert.False(File.Exists(_temporary.File("tavrn.db-wal")), "A clean stop leaves only the database file.");
    }

    [Theory]
    [InlineData("""{ "keepLogDays": 0 }""")]
    [InlineData("""{ "port": 70000 }""")]
    [InlineData("""{ "keepLogDay": 14 }""")]
    [InlineData("not json")]
    public async Task Run_WithUnusableSettings_EndsWithFailure(string settings)
    {
        await File.WriteAllTextAsync(_temporary.File("settings.json"), settings, TestContext.Current.CancellationToken);

        int exitCode = await ServerHost.RunAsync(new StartOptions(_temporary.Path), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Failure, exitCode);
    }

    [Fact]
    public async Task Run_WhenThePortIsTaken_EndsWithFailureAndLogsIt()
    {
        int port = _temporary.WriteSettingsWithFreePort();
        using var other = new TcpListener(IPAddress.Any, port);
        other.Start();

        // If the Server starts after all, this stops it, so the test fails instead of running forever.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        int exitCode = await ServerHost.RunAsync(new StartOptions(_temporary.Path), timeout.Token);

        Assert.Equal(ExitCode.Failure, exitCode);
        Assert.Contains($"ERROR PortUnavailable Port {port} cannot be used.", ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WhereAFileIsInTheWayOfTheDataFolder_EndsWithFailure()
    {
        string path = _temporary.File("data");
        await File.WriteAllTextAsync(path, "", TestContext.Current.CancellationToken);

        int exitCode = await ServerHost.RunAsync(new StartOptions(path), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Failure, exitCode);
    }

    [Fact]
    public async Task Run_WithADatabaseOfANewerVersion_EndsWithFailureAndKeepsTheFile()
    {
        SchemaChange[] newer = [.. SchemaChanges.FromAssembly(typeof(ServerHost).Assembly), new(2, "from_the_future", "CREATE TABLE future (id INTEGER) STRICT")];
        Assert.True(Database.TryOpen(_temporary.File("tavrn.db"), newer, TimeProvider.System, out Database? database));
        await database.DisposeAsync();
        byte[] before = await File.ReadAllBytesAsync(_temporary.File("tavrn.db"), TestContext.Current.CancellationToken);

        int exitCode = await ServerHost.RunAsync(new StartOptions(_temporary.Path), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Failure, exitCode);
        Assert.Equal(before, await File.ReadAllBytesAsync(_temporary.File("tavrn.db"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Run_WithADamagedDatabase_EndsWithFailure()
    {
        await File.WriteAllTextAsync(_temporary.File("tavrn.db"), new string('x', 5_000), TestContext.Current.CancellationToken);

        int exitCode = await ServerHost.RunAsync(new StartOptions(_temporary.Path), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCode.Failure, exitCode);
    }

    private string ReadLog()
    {
        string[] files = Directory.GetFiles(Path.Combine(_temporary.Path, "logs"));
        if (files.Length == 0)
        {
            return "";
        }

        // The Server may still be writing, so the file is opened without locking it.
        using var stream = new FileStream(files[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task<string> WaitForLogAsync(string eventName)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        while (true)
        {
            string log = ReadLog();
            if (log.Contains(eventName, StringComparison.Ordinal))
            {
                return log;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}
