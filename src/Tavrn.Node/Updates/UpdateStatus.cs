namespace Tavrn.Node.Updates;

/// <summary>What the Node knows about new versions at the moment.</summary>
/// <param name="NewVersion">A version that can be installed. Nothing if there is none.</param>
/// <param name="PublishedAt">When it was published, in milliseconds since 1970, UTC.</param>
/// <param name="CheckedAt">When the Node last asked. Nothing if it has not since its start.</param>
/// <param name="Problem">Why the last check or installation did not work.</param>
/// <param name="IsInstalling">True from the download until the restart.</param>
internal sealed record UpdateStatus(
    string? NewVersion,
    long? PublishedAt,
    long? CheckedAt,
    UpdateProblem Problem,
    bool IsInstalling);
