using System.Buffers;

namespace Tavrn.Node.Mail;

/// <summary>The rules for email addresses that the Node writes to.</summary>
internal static class EmailAddress
{
    private const int LongestLength = 254;

    // Visible ASCII characters without those that have a special meaning in the head of an email, so nobody can slip in
    // a second recipient. Browsers already turn the domain of an address like "a@müller.example" into ASCII.
    private static readonly SearchValues<char> s_allowed = SearchValues.Create(
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.!#$%&'*+-/=?^_`{|}~@");

    /// <summary>Only catches mix-ups and attacks. Whether the address exists shows once an email arrives.</summary>
    public static bool IsAllowed(string email)
    {
        int at = email.IndexOf('@', StringComparison.Ordinal);
        return email.Length <= LongestLength
            && at > 0
            && at < email.Length - 1
            && email.LastIndexOf('@') == at
            && !email.AsSpan().ContainsAnyExcept(s_allowed);
    }
}
