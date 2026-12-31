using Tavrn.Node.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Accounts;

public sealed class AccountStoreTests
{
    [Theory]
    [InlineData(0, 7)]
    [InlineData(4_499_999, 7)]
    [InlineData(4_500_000, 8)]
    [InlineData(44_999_999, 8)]
    [InlineData(45_000_000, 9)]
    public void ChooseDigits_GetsLongerOnceHalfOfTheNumbersAreUsed(long accountCount, int digits)
    {
        Assert.Equal(digits, AccountStore.ChooseDigits(accountCount));
    }
}
