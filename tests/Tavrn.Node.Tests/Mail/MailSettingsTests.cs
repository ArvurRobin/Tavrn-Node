using Tavrn.Node.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Mail;

public sealed class MailSettingsTests
{
    private static readonly MailSettings s_settings = new(
        "smtp.example.org",
        465,
        MailEncryption.Tls,
        "node",
        "node@example.org",
        "https://chat.example.org");

    [Fact]
    public void Tidy_RemovesSpacesAndTheSlashAtTheEnd()
    {
        MailSettings entered = s_settings with
        {
            Host = " smtp.example.org ",
            Sender = "node@example.org ",
            NodeAddress = "https://chat.example.org/ ",
        };

        Assert.Equal(s_settings, entered.Tidy());
    }

    [Theory]
    [InlineData("https://chat.example.org:8443")]
    [InlineData("http://192.168.0.5:8080")]
    public void Tidy_AcceptsAddressesWithAPort(string address)
    {
        Assert.Equal(address, (s_settings with { NodeAddress = address }).Tidy()?.NodeAddress);
    }

    [Theory]
    [InlineData("")]
    [InlineData("chat.example.org")]
    [InlineData("ftp://chat.example.org")]
    [InlineData("https://chat.example.org/page")]
    [InlineData("https://chat.example.org/?a=b")]
    [InlineData("https://chat.example.org/#a")]
    [InlineData("https://name@chat.example.org")]
    [InlineData("javascript:alert(1)")]
    public void Tidy_RefusesWhatIsNoAddressOfANode(string address)
    {
        Assert.Null((s_settings with { NodeAddress = address }).Tidy());
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("smtp.example.org", false)]
    [InlineData("192.168.0.5", false)]
    [InlineData("localhost.example.org", false)]
    public void Tidy_AllowsNoEncryptionOnlyOnThisMachine(string host, bool isAllowed)
    {
        MailSettings settings = s_settings with { Host = host, Encryption = MailEncryption.None };

        Assert.Equal(isAllowed, settings.Tidy() is not null);
    }

    [Fact]
    public void Tidy_RefusesOtherWrongParts()
    {
        Assert.Null((s_settings with { Host = "" }).Tidy());
        Assert.Null((s_settings with { Host = "two words" }).Tidy());
        Assert.Null((s_settings with { Port = 0 }).Tidy());
        Assert.Null((s_settings with { Port = 65_536 }).Tidy());
        Assert.Null((s_settings with { Encryption = (MailEncryption)9 }).Tidy());
        Assert.Null((s_settings with { Username = "a\nb" }).Tidy());
        Assert.Null((s_settings with { Sender = "node" }).Tidy());
    }
}
