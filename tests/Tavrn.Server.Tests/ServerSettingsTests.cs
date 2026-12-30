using Xunit;

namespace Tavrn.Server.Tests;

public sealed class ServerSettingsTests
{
    [Fact]
    public void FindProblem_WithDefaultValues_FindsNone()
    {
        Assert.Null(new ServerSettings().FindProblem());
    }

    [Fact]
    public void DefaultValues_AreTheDocumentedOnes()
    {
        var settings = new ServerSettings();

        Assert.Equal(8080, settings.Port);
        Assert.Equal(14, settings.KeepLogDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65_536)]
    public void FindProblem_WithPortOutOfRange_NamesTheSetting(int port)
    {
        var settings = new ServerSettings { Port = port };

        Assert.Contains("port", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void FindProblem_WithLogDaysOutOfRange_NamesTheSetting(int days)
    {
        var settings = new ServerSettings { KeepLogDays = days };

        Assert.Contains("keepLogDays", settings.FindProblem(), StringComparison.Ordinal);
    }
}
