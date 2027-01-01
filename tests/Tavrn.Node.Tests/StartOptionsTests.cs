using Xunit;

namespace Tavrn.Node.Tests;

public sealed class StartOptionsTests
{
    [Fact]
    public void Parse_WithoutArguments_UsesTheStandardFolder()
    {
        StartOptions? options = StartOptions.Parse([]);

        Assert.EndsWith("tavrn-node", options?.DataFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithDataFolder_UsesIt()
    {
        StartOptions? options = StartOptions.Parse(["--data-folder", "/srv/tavrn"]);

        Assert.Equal("/srv/tavrn", options?.DataFolder);
    }

    [Theory]
    [InlineData(null, "tavrn-node", "reset-node-admin")]
    [InlineData("Robin", "tavrn-node", "reset-node-admin", "Robin")]
    [InlineData(null, "/srv/tavrn", "reset-node-admin", "--data-folder", "/srv/tavrn")]
    [InlineData("Robin", "/srv/tavrn", "reset-node-admin", "Robin", "--data-folder", "/srv/tavrn")]
    public void Parse_WithReset_ReadsNameAndFolder(string? username, string folder, params string[] arguments)
    {
        StartOptions options = StartOptions.Parse(arguments)!;

        Assert.Equal(StartCommand.ResetNodeAdmin, options.Command);
        Assert.Equal(username, options.NodeAdmin);
        Assert.EndsWith(folder, options.DataFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithRestore_ReadsEverything()
    {
        StartOptions options = StartOptions.Parse(
            ["restore", "backup", "--recovery-file", "recovery", "--without-deletions", "--data-folder", "/srv"])!;

        Assert.Equal(StartCommand.Restore, options.Command);
        Assert.Equal("backup", options.File);
        Assert.Equal("recovery", options.RecoveryFile);
        Assert.True(options.IgnoresDeletions);
        Assert.Equal("/srv", options.DataFolder);
    }

    [Fact]
    public void Parse_WithMove_ReadsTheFile()
    {
        StartOptions options = StartOptions.Parse(["move", "file"])!;

        Assert.Equal(StartCommand.Move, options.Command);
        Assert.Equal("file", options.File);
    }

    [Fact]
    public void Parse_FromTheStarter_KnowsIt()
    {
        StartOptions options = StartOptions.Parse(["--data-folder", "/srv", "--started", "--closed"])!;

        Assert.Equal(StartCommand.Run, options.Command);
        Assert.True(options.IsStarted);
        Assert.True(options.IsClosed);
    }

    [Theory]
    [InlineData("restore")]
    [InlineData("restore", "--data-folder", "/srv")]
    [InlineData("move")]
    [InlineData("move", "file", "--recovery-file", "recovery")]
    [InlineData("--without-deletions")]
    [InlineData("--data-folder")]
    [InlineData("--data-folder", "")]
    [InlineData("--data-folder", "/srv/tavrn", "more")]
    [InlineData("--unknown")]
    [InlineData("reset-node-admin", "")]
    [InlineData("reset-node-admin", "--data-folder")]
    [InlineData("reset-node-admin", "Robin", "Anna")]
    public void Parse_WithSenselessArguments_IsRefused(params string[] arguments)
    {
        Assert.Null(StartOptions.Parse(arguments));
    }
}
