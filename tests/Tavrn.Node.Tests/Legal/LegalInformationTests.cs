using Tavrn.Node.Legal;
using Xunit;

namespace Tavrn.Node.Tests.Legal;

public sealed class LegalInformationTests
{
    private static readonly LegalInformation s_complete =
        new("Example Group", "Example Street 1\nExample City", "contact@example.org", "", "Be kind.");

    [Fact]
    public void Information_IsCompleteWithoutTheOptionalPart()
    {
        Assert.True(s_complete.IsComplete);
        Assert.False((s_complete with { OperatorName = "" }).IsComplete);
        Assert.False((s_complete with { PostalAddress = "" }).IsComplete);
        Assert.False((s_complete with { Email = "" }).IsComplete);
        Assert.False((s_complete with { Rules = "" }).IsComplete);
    }

    [Fact]
    public void Tidy_RemovesSpacesAroundEachPart_SoSpacesAloneAreNotComplete()
    {
        LegalInformation? tidy = (s_complete with { PostalAddress = " One\r\nTwo ", Rules = " \n " }).Tidy();

        Assert.Equal("One\nTwo", tidy?.PostalAddress);
        Assert.False(tidy?.IsComplete);
    }

    [Theory]
    [InlineData("")]
    [InlineData("someone@example.org")]
    public void Tidy_AcceptsAnEmailAddressOrNone(string email)
    {
        Assert.NotNull((s_complete with { Email = email }).Tidy());
    }

    [Theory]
    [InlineData("someone")]
    [InlineData("@example.org")]
    [InlineData("someone@")]
    [InlineData("some one@example.org")]
    public void Tidy_RefusesWhatIsNoEmailAddress(string email)
    {
        Assert.Null((s_complete with { Email = email }).Tidy());
    }

    [Fact]
    public void Tidy_RefusesTextThatIsTooLongOrHasControlCharacters()
    {
        Assert.Null((s_complete with { OperatorName = "Two\nlines" }).Tidy());
        Assert.Null((s_complete with { Rules = "Bell \a" }).Tidy());
        Assert.Null((s_complete with { Rules = new string('x', 8_001) }).Tidy());
    }
}
