namespace Tavrn.Node.Legal;

/// <summary>What the Node Admin adds to the legal information page. Parts that are not given yet are empty.</summary>
/// <param name="OperatorName">The person or group that runs the Node.</param>
/// <param name="PostalAddress">Can have several lines.</param>
/// <param name="Email">Where people can reach the operator.</param>
/// <param name="MorePrivacy">Added to the Node's own privacy notice, such as the hosting company. Optional.</param>
/// <param name="Rules">The basic rules for everyone on the Node.</param>
internal sealed record LegalInformation(
    string OperatorName,
    string PostalAddress,
    string Email,
    string MorePrivacy,
    string Rules)
{
    private const int LongestName = 100;
    private const int LongestAddress = 500;
    private const int LongestEmail = 254;
    private const int LongestMorePrivacy = 4_000;
    private const int LongestRules = 8_000;

    /// <summary>True once everything needed is there. Open sign-up depends on it.</summary>
    public bool IsComplete => OperatorName != "" && PostalAddress != "" && Email != "" && Rules != "";

    /// <summary>Returns the information without spaces around each part, or nothing if a part is not allowed.</summary>
    public LegalInformation? Tidy()
    {
        var tidy = new LegalInformation(
            OperatorName.Trim(),
            TidyLines(PostalAddress),
            Email.Trim(),
            TidyLines(MorePrivacy),
            TidyLines(Rules));

        bool isAllowed = IsLine(tidy.OperatorName, LongestName)
            && IsText(tidy.PostalAddress, LongestAddress)
            && IsEmail(tidy.Email)
            && IsText(tidy.MorePrivacy, LongestMorePrivacy)
            && IsText(tidy.Rules, LongestRules);

        return isAllowed ? tidy : null;
    }

    private static string TidyLines(string text)
    {
        return text.ReplaceLineEndings("\n").Trim();
    }

    private static bool IsLine(string text, int longest)
    {
        return text.Length <= longest && !text.Any(char.IsControl);
    }

    private static bool IsText(string text, int longest)
    {
        return text.Length <= longest && !text.Any(letter => char.IsControl(letter) && letter is not '\n' and not '\t');
    }

    /// <summary>Only catches mix-ups, such as a name in the wrong field.</summary>
    private static bool IsEmail(string text)
    {
        bool looksLikeOne = text.Contains('@') && !text.StartsWith('@') && !text.EndsWith('@') && !text.Contains(' ');
        return text == "" || (looksLikeOne && IsLine(text, LongestEmail));
    }
}
