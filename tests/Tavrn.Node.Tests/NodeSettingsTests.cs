using Xunit;

namespace Tavrn.Node.Tests;

public sealed class NodeSettingsTests
{
    [Fact]
    public void FindProblem_WithDefaultValues_FindsNone()
    {
        Assert.Null(new NodeSettings().FindProblem());
    }

    [Fact]
    public void DefaultValues_AreTheDocumentedOnes()
    {
        var settings = new NodeSettings();

        Assert.Equal(8080, settings.Port);
        Assert.Equal(14, settings.KeepLogDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65_536)]
    public void FindProblem_WithPortOutOfRange_NamesTheSetting(int port)
    {
        var settings = new NodeSettings { Port = port };

        Assert.Contains("port", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void FindProblem_WithLogDaysOutOfRange_NamesTheSetting(int days)
    {
        var settings = new NodeSettings { KeepLogDays = days };

        Assert.Contains("keepLogDays", settings.FindProblem(), StringComparison.Ordinal);
    }

    [Fact]
    public void FindProblem_WithSomethingElseThanAVpnNetwork_NamesIt()
    {
        var right = new NodeSettings { VpnNetworks = ["100.64.0.0/10", "fd00::/8"] };
        var wrong = new NodeSettings { VpnNetworks = ["100.64.0.0/10", "my VPN"] };

        Assert.Null(right.FindProblem());
        Assert.Contains("'my VPN'", wrong.FindProblem(), StringComparison.Ordinal);
    }
}
