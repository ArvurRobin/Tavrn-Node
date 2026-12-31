using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class UsernameTests
{
    [Theory]
    [InlineData("abc")]
    [InlineData("Robin_1-x")]
    [InlineData("12345678901234567890123456789012")]
    public void IsAllowed_WithinTheRules(string username)
    {
        Assert.True(Username.IsAllowed(username));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("two words")]
    [InlineData("Node#abc")]
    [InlineData("a.b.c")]
    [InlineData("Jörg")]
    [InlineData("Rоbin")]
    public void IsAllowed_OutsideTheRules_IsNot(string username)
    {
        Assert.False(Username.IsAllowed(username));
    }
}
