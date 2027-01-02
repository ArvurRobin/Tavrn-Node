using Tavrn.Hosting.Storage;
using Tavrn.Node.Files;

namespace Tavrn.Node.Exports;

/// <summary>An uploaded file that belongs into an export.</summary>
/// <param name="Position">Its place in the list.</param>
/// <param name="Id">The same ID as in the data.</param>
/// <param name="Name">What it was called when it was sent.</param>
/// <param name="Hash">Where the content is.</param>
/// <param name="Type">What it is.</param>
internal sealed record ExportedFile(ExportPosition Position, string Id, string Name, byte[] Hash, MediaType Type)
{
    private const int LongestExtension = 10;

    /// <summary>
    /// How it is called in the archive. The original names can appear twice, and some are not possible on every system.
    /// </summary>
    public string ArchiveName => $"files/{Id}{FindExtension()}";

    /// <summary>Reads a row of a query that returns the position, and then these values in this order.</summary>
    public static ExportedFile Read(SqliteRow row)
    {
        return new ExportedFile(
            new ExportPosition(row.GetInt64(0), row.GetInt64(1)),
            row.GetString(2),
            row.GetString(3),
            row.GetBytes(4),
            (MediaType)row.GetInt64(5));
    }

    private string FindExtension()
    {
        string extension = Path.GetExtension(Name);
        if (extension.Length is > 1 and <= LongestExtension && extension.Skip(1).All(char.IsAsciiLetterOrDigit))
        {
            return extension;
        }

        // Stickers and emojis have names without an ending.
        string type = MediaTypes.GetName(Type);
        return Type == MediaType.Unknown ? "" : "." + type[(type.IndexOf('/') + 1)..];
    }
}
