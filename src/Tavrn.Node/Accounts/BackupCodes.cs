using Tavrn.Hosting.Security;

namespace Tavrn.Node.Accounts;

/// <summary>The codes that replace a lost second factor. Every account gets the same number of them.</summary>
internal static class BackupCodes
{
    private const int Count = 10;

    public static OneTimeCode[] Create()
    {
        return [.. Enumerable.Range(0, Count).Select(_ => OneTimeCode.Create())];
    }

    /// <summary>Only for the owner of the account, and only once.</summary>
    public static string[] Reveal(IReadOnlyList<OneTimeCode> codes)
    {
        return [.. codes.Select(code => code.Reveal())];
    }
}
