namespace Tavrn.Node.Accounts;

/// <summary>What became of an attempt to change the username.</summary>
internal enum RenameResult
{
    Renamed,

    /// <summary>Someone else has or had the name, or a Node Admin keeps it for someone.</summary>
    UsernameTaken,

    /// <summary>Too many earlier names of this account are still reserved.</summary>
    TooManyChanges,
}
