using Tavrn.Node.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Mail;

public sealed class EmailAddressTests
{
    [Theory]
    [InlineData("someone@example.org", true)]
    [InlineData("first.last+chat@mail.example.org", true)]
    [InlineData("someone@localhost", true)]
    [InlineData("", false)]
    [InlineData("someone", false)]
    [InlineData("@example.org", false)]
    [InlineData("someone@", false)]
    [InlineData("a@b@example.org", false)]
    [InlineData("some one@example.org", false)]
    [InlineData("a@example.org,b@example.org", false)]
    [InlineData("a@example.org\r\nBcc: b", false)]
    [InlineData("<a@example.org>", false)]
    public void IsAllowed_RefusesMixUpsAndSecondRecipients(string email, bool isAllowed)
    {
        Assert.Equal(isAllowed, EmailAddress.IsAllowed(email));
    }

    [Fact]
    public void IsAllowed_RefusesVeryLongAddresses()
    {
        Assert.False(EmailAddress.IsAllowed(new string('a', 250) + "@b.de"));
    }
}
