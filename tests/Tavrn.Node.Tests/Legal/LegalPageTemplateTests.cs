using System.Text;
using Tavrn.Node.Legal;
using Xunit;

namespace Tavrn.Node.Tests.Legal;

public sealed class LegalPageTemplateTests
{
    private const string NotFilledIn = "has not filled this in yet";

    [Fact]
    public void EmptyInformation_ShowsThePrivacyNoticeAndNamesTheGaps()
    {
        string page = Fill(new LegalInformation("", "", "", "", ""));

        Assert.Contains("Privacy notice", page, StringComparison.Ordinal);
        Assert.Equal(4, page.Split(NotFilledIn).Length - 1);
        Assert.DoesNotContain("{{", page, StringComparison.Ordinal);
    }

    [Fact]
    public void CompleteInformation_IsShownWithoutGaps()
    {
        string page = Fill(new LegalInformation("Group", "Street 1", "a@example.org", "Hosted by X.", "Be kind."));

        Assert.All(["Group", "Street 1", "Hosted by X.", "Be kind."], text => Assert.Contains(text, page));
        Assert.Contains("href=\"mailto:a@example.org\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(NotFilledIn, page, StringComparison.Ordinal);
    }

    [Fact]
    public void EnteredText_CannotBringItsOwnCodeOrPlaces()
    {
        string page = Fill(new LegalInformation("{{rules}}", "<script>", "\"><img>@example.org", "", "Be kind."));

        Assert.Contains("{{rules}}", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<img>", page, StringComparison.Ordinal);
    }

    private static string Fill(LegalInformation information)
    {
        return Encoding.UTF8.GetString(LegalPageTemplate.Fill(information, inactiveMonths: 24));
    }
}
