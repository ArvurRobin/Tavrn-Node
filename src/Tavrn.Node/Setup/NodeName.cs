namespace Tavrn.Node.Setup;

/// <summary>The rules for the display name of the Node, which people see but never have to type.</summary>
internal static class NodeName
{
    private const int LongestLength = 64;

    /// <summary>Returns the name without spaces around it, or nothing if it is not allowed.</summary>
    public static string? Tidy(string entered)
    {
        string name = entered.Trim();
        return name.Length is > 0 and <= LongestLength && !name.Any(char.IsControl) ? name : null;
    }
}
