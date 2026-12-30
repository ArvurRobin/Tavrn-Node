using Xunit;

namespace Tavrn.Server.Tests;

public sealed class ServerSettingsTests
{
    [Fact]
    public void FindProblem_WithDefaultValues_FindsNone()
    {
        Assert.Null(new ServerSettings().FindProblem());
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
