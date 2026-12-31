using System.Globalization;
using System.Net;
using System.Text;

namespace Tavrn.Node.Legal;

/// <summary>Turns the legal information into a finished page that works without JavaScript.</summary>
internal static class LegalPageTemplate
{
    private const string FileName = "legal-page.html";
    private const string PlaceStart = "{{";
    private const string PlaceEnd = "}}";

    /// <param name="information">What the Node Admin has entered.</param>
    /// <param name="inactiveMonths">After how many months without use an account is deleted.</param>
    public static byte[] Fill(LegalInformation information, int inactiveMonths)
    {
        // The template is cut at its places first. Text of the Node Admin is therefore never searched for places.
        string[] parts = ReadTemplate().Split(PlaceStart);
        var page = new StringBuilder(parts[0]);
        foreach (string part in parts.Skip(1))
        {
            int end = part.IndexOf(PlaceEnd, StringComparison.Ordinal);
            page.Append(FillPlace(part[..end], information, inactiveMonths));
            page.Append(part.AsSpan(end + PlaceEnd.Length));
        }

        return Encoding.UTF8.GetBytes(page.ToString());
    }

    private static string FillPlace(string place, LegalInformation information, int inactiveMonths)
    {
        return place switch
        {
            "operator-name" => Show(information.OperatorName),
            "postal-address" => Show(information.PostalAddress),
            "email" => ShowEmail(information.Email),
            "more-privacy" => information.MorePrivacy == "" ? "" : Show(information.MorePrivacy),
            "inactive-months" => inactiveMonths.ToString(CultureInfo.InvariantCulture),
            "rules" => Show(information.Rules),
            _ => throw new InvalidOperationException($"The template of the legal page has an unknown place '{place}'."),
        };
    }

    private static string Show(string text)
    {
        return text == ""
            ? "<p class=\"hint\">The Node Admin has not filled this in yet.</p>"
            : $"<p class=\"lines\">{WebUtility.HtmlEncode(text)}</p>";
    }

    private static string ShowEmail(string email)
    {
        if (email == "")
        {
            return Show(email);
        }

        // Not every mail program understands an escaped "@".
        string target = Uri.EscapeDataString(email).Replace("%40", "@", StringComparison.Ordinal);
        return $"<p><a href=\"mailto:{target}\">{WebUtility.HtmlEncode(email)}</a></p>";
    }

    private static string ReadTemplate()
    {
        using Stream stream = typeof(LegalPageTemplate).Assembly.GetManifestResourceStream(FileName)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
