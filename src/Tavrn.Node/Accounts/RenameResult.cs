namespace Tavrn.Node.Accounts;

/// <summary>
/// What became of an attempt to change the username. The numbers are stored for repeated requests, so they never
/// change.
/// </summary>
internal enum RenameResult
{
    Renamed = 0,

    /// <summary>Someone else has or had the name, or a Node Admin keeps it for someone.</summary>
    UsernameTaken = 1,

    /// <summary>Too many earlier names of this account are still reserved.</summary>
    TooManyChanges = 2,
}
