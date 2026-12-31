using System.Buffers;

namespace Tavrn.Node.Accounts;

/// <summary>The rules for usernames.</summary>
internal static class Username
{
    private const int ShortestLength = 3;
    private const int LongestLength = 32;

    // Only these, so that nobody can imitate a name with letters that look the same.
    private static readonly SearchValues<char> s_allowed =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    public static bool IsAllowed(string username)
    {
        return username.Length is >= ShortestLength and <= LongestLength
            && !username.AsSpan().ContainsAnyExcept(s_allowed);
    }

    /// <summary>Tells whether a username could begin with this word, which can be empty.</summary>
    public static bool CanBeginWith(string word)
    {
        return word.Length <= LongestLength && !word.AsSpan().ContainsAnyExcept(s_allowed);
    }
}
