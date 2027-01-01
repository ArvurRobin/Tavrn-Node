namespace Tavrn.Node.Administration;

/// <summary>A backup in the list of the page.</summary>
/// <param name="CreatedAt">In milliseconds since 1970, UTC.</param>
/// <param name="SizeBytes">The size of the file.</param>
internal sealed record ListedBackup(long CreatedAt, long SizeBytes);
