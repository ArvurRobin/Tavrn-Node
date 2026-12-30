using Xunit;

namespace Tavrn.Server.Tests;

public sealed class StartOptionsTests
{
    [Fact]
    public void Parse_WithoutArguments_UsesTheStandardFolder()
    {
        StartOptions? options = StartOptions.Parse([]);

        Assert.EndsWith("tavrn-server", options?.DataFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_WithDataFolder_UsesIt()
    {
        StartOptions? options = StartOptions.Parse(["--data-folder", "/srv/tavrn"]);

        Assert.Equal("/srv/tavrn", options?.DataFolder);
    }

    [Theory]
    [InlineData("--data-folder")]
    [InlineData("--data-folder", "")]
    [InlineData("--data-folder", "/srv/tavrn", "more")]
    [InlineData("--unknown")]
    public void Parse_WithSenselessArguments_IsRefused(params string[] arguments)
    {
        Assert.Null(StartOptions.Parse(arguments));
    }
}
