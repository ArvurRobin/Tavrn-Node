using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Hosting.Updates;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Updates;

/// <summary>
/// Lets a real Node try a new version. The new one is a script that starts the same program again, or one that is
/// broken.
/// </summary>
public sealed class UpdatedNodeTests : IDisposable
{
    private static readonly Version s_next = new(9, 0, 0);

    private readonly TemporaryFolder _temporary = new();
    private readonly TestReleases _releases = new();
    private readonly CancellationTokenSource _stop = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private static string OwnProgram => Path.Combine(AppContext.BaseDirectory, "Tavrn.Node");

    public void Dispose()
    {
        _stop.Dispose();
        _releases.Dispose();
        _temporary.Dispose();
    }

    [Fact]
    public async Task NewVersion_ThatWorks_IsKeptAndLetsPeopleIn()
    {
        int port = await PrepareAsync($"#!/bin/sh\nexec '{OwnProgram}' \"$@\"\n");

        Task<int> run = RunStarterAsync();
        await WaitForPageAsync(port);
        await _stop.CancelAsync();

        Assert.Equal(ExitCode.Success, await run);
        UpdateState state = new UpdateFiles(DataFolder.Open(_temporary.Path)).Load();
        Assert.Equal(("9.0.0", null, null), (state.Current, state.Next, state.Failed));
        Assert.False(File.Exists(_temporary.File("before-update.db")));
    }

    [Theory]
    [InlineData("exit 1")]
    [InlineData("exit 0")]
    [InlineData("kill -9 $$")]
    public async Task NewVersion_ThatBreaksAfterChangingTheDatabase_IsUndone(string end)
    {
        // The data folder is the second argument, after "--data-folder".
        int port = await PrepareAsync($"#!/bin/sh\necho broken > \"$2/tavrn.db\"\n{end}\n");

        Task<int> run = RunStarterAsync();
        await WaitForPageAsync(port);
        await _stop.CancelAsync();

        Assert.Equal(ExitCode.Success, await run);
        UpdateState state = new UpdateFiles(DataFolder.Open(_temporary.Path)).Load();
        Assert.Equal((null, null, "9.0.0"), (state.Current, state.Next, state.Failed));
        Assert.Equal("kept", ReadNote());
    }

    /// <summary>Runs a Node once, writes something into its database, and prepares version 9.</summary>
    private async Task<int> PrepareAsync(string script)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("A script cannot stand in for a program on Windows. There, the build tests a real update.");
        }

        int port = TestSettings.WriteWithFreePort(_temporary);
        using (NodeProgram node = NodeProgram.Start(_temporary.Path))
        {
            await node.WaitForLogAsync("NodeStarted", TestEnd);
            node.AskToStop();
            await node.WaitForExitAsync(TestEnd);
        }

        using (SqliteConnection connection = Connect())
        {
            connection.Run("CREATE TABLE note (text TEXT); INSERT INTO note VALUES ('kept')");
        }

        var files = new UpdateFiles(DataFolder.Open(_temporary.Path));
        Release release = _releases.Publish(s_next.ToString(), script);
        new InstalledPrograms(files.ProgramFolder, _releases.Trust).Install(release, _releases.PackageFile("9.0.0"));
        files.Prepare(s_next);
        return port;
    }

    private Task<int> RunStarterAsync()
    {
        var options = new StarterOptions(
            DataFolder.Open(_temporary.Path),
            _releases.Trust,
            new Version(1, 0, 0),
            OwnProgram,
            ["--data-folder", _temporary.Path]);
        return new Starter(options, () => { }).RunAsync(_stop.Token);
    }

    /// <summary>Waits until the Node lets people in. Before, it only answers that it is being updated.</summary>
    private static async Task WaitForPageAsync(int port)
    {
        using var browser = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestEnd);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            try
            {
                using HttpResponseMessage page = await browser.GetAsync($"http://127.0.0.1:{port}/", limit.Token);
                if (page.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Not started yet.
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }
    }

    private SqliteConnection Connect()
    {
        var connection = new SqliteConnection($"Data Source={_temporary.File("tavrn.db")};Pooling=False");
        connection.Open();
        return connection;
    }

    private string? ReadNote()
    {
        using SqliteConnection connection = Connect();
        return connection.ReadValue("SELECT text FROM note") as string;
    }
}
