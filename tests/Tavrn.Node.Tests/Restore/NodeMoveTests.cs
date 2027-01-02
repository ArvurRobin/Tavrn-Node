using Tavrn.Node.Files;
using Tavrn.Node.Tests.Files;
using Xunit;

namespace Tavrn.Node.Tests.Restore;

/// <summary>Moves a Node to another machine with the finished program.</summary>
public sealed class NodeMoveTests : IAsyncLifetime
{
    private const string Password = "password of the file";

    private readonly RunningNode _node = new();
    private readonly RestoreCommand _other = new();

    private string[] _codes = [];

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private string TransferFile => _other.PathOf("node.transfer");

    public async ValueTask InitializeAsync()
    {
        await _node.StartAsync(TestEnd);
        _codes = await _node.SetUpAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        _node.Dispose();
        _other.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Move_TakesEverythingAlongAndStopsTheOldNode()
    {
        using var app = new FileApp();
        await app.LogInAsync(_node, "Robin", _codes[0]);
        await app.SendAsync("an uploaded file"u8.ToArray());
        _node.Program.Kill();
        await _node.Program.WaitForExitAsync(TestEnd);

        (int moved, string output, string errors) = await MoveAsync(Password);
        (int restored, _, string problems) = await _other.RunAsync(Password, "restore", TransferFile);

        Assert.Equal((ExitCode.Success, ""), (moved, errors));
        Assert.Equal((ExitCode.Success, ""), (restored, problems));
        Assert.DoesNotContain(Password, output, StringComparison.Ordinal);
        foreach (string name in new[] { "node.key", "backup.key", "secrets.key", "settings.json" })
        {
            Assert.Equal(
                await File.ReadAllBytesAsync(Path.Combine(_node.FolderPath, name), TestEnd),
                await File.ReadAllBytesAsync(_other.PathOf(name), TestEnd));
        }

        string file = Assert.Single(new ContentFolder(_other.Folder).ListContents()).Path;
        Assert.Equal("an uploaded file", await File.ReadAllTextAsync(file, TestEnd));

        // The new one runs with the same port and data. The old one refuses to start, also without the port in use.
        (int old, _, string reason) = await RestoreCommand.RunInAsync(_node.FolderPath, password: null);
        Assert.Equal(ExitCode.NeedsAttention, old);
        Assert.Contains("was moved to another machine", reason, StringComparison.Ordinal);
        using NodeProgram node = NodeProgram.Start(_other.Folder);
        await node.WaitForLogAsync("INFO NodeStarted", TestEnd);
        string page = await _node.Browser.GetStringAsync("/legal", TestEnd);
        Assert.Contains("Example Group", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Move_WhileTheNodeRunsOrWithAShortPassword_ChangesNothing()
    {
        (int running, _, string inUse) = await MoveAsync(Password);
        _node.Program.Kill();
        await _node.Program.WaitForExitAsync(TestEnd);
        (int shortOne, _, string tooShort) = await MoveAsync("short");

        Assert.NotEqual(ExitCode.Success, running);
        Assert.NotEqual("", inUse);
        Assert.Equal(ExitCode.NeedsAttention, shortOne);
        Assert.Contains("at least 12 characters", tooShort, StringComparison.Ordinal);
        Assert.False(File.Exists(TransferFile));
        Assert.False(File.Exists(Path.Combine(_node.FolderPath, "moved.txt")));
    }

    [Fact]
    public async Task Move_ToAnExistingFileOrFromAnEmptyFolder_IsRefused()
    {
        await File.WriteAllTextAsync(TransferFile, "mine", TestEnd);

        (int existing, _, _) = await MoveAsync(Password);
        (int empty, _, string nothing) = await _other.RunAsync(Password, "move", _other.PathOf("new"));

        Assert.Equal(ExitCode.NeedsAttention, existing);
        Assert.Equal("mine", await File.ReadAllTextAsync(TransferFile, TestEnd));
        Assert.Equal(ExitCode.NeedsAttention, empty);
        Assert.Contains("holds no data of a Node", nothing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_OfATransferFileWithAWrongPassword_IsRefused()
    {
        _node.Program.Kill();
        await _node.Program.WaitForExitAsync(TestEnd);
        await MoveAsync(Password);

        (int exitCode, _, string errors) = await _other.RunAsync("another password", "restore", TransferFile);

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.Contains("Is the password right?", errors, StringComparison.Ordinal);
        Assert.False(File.Exists(_other.PathOf("tavrn.db")));
    }

    private Task<(int ExitCode, string Output, string Errors)> MoveAsync(string password)
    {
        return RestoreCommand.RunInAsync(_node.FolderPath, password, "move", TransferFile);
    }
}
