namespace Tavrn.Node.Servers;

/// <summary>The rules for texts that people type.</summary>
internal static class EnteredText
{
    public const int LongestName = 50;
    public const int LongestDisplayName = 64;
    public const int LongestTopic = 500;
    public const int LongestReason = 500;
    public const int LongestApplication = 500;
    public const int LongestRules = 10_000;
    public const int LongestMessage = 4000;

    /// <summary>
    /// Returns a text of one line without spaces around it, or nothing if it is empty or not allowed.
    /// </summary>
    public static string? TidyName(string entered, int longest = LongestName)
    {
        string name = entered.Trim();
        return name.Length > 0 && name.Length <= longest && !name.Any(char.IsControl) ? name : null;
    }

    /// <summary>Returns a text of any number of lines, which can be empty, or nothing if it is not allowed.</summary>
    public static string? TidyText(string entered, int longest)
    {
        string text = entered.ReplaceLineEndings("\n").Trim();
        return text.Length <= longest && !text.Any(letter => char.IsControl(letter) && letter != '\n') ? text : null;
    }

    /// <summary>
    /// Returns the text of a message, or nothing if it is empty or not allowed. Lines can be indented, because people
    /// also send code.
    /// </summary>
    public static string? TidyMessage(string entered)
    {
        string text = entered.ReplaceLineEndings("\n").TrimEnd().TrimStart('\n');
        bool isAllowed = text.Length is > 0 and <= LongestMessage
            && !text.Any(letter => char.IsControl(letter) && letter is not ('\n' or '\t'));
        return isAllowed ? text : null;
    }

    /// <summary>Returns a reason, or nothing if it is missing or not allowed.</summary>
    public static string? TidyReason(string entered)
    {
        return TidyText(entered, LongestReason) is { Length: > 0 } reason ? reason : null;
    }
}
