namespace Tavrn.Node.Exports;

/// <summary>What an export contains.</summary>
/// <param name="Sections">The lists in "data.json".</param>
/// <param name="FilesSql">
/// Reads the files after "$server" and "$item", see <see cref="ExportedFile.Read"/>. Its first two columns say how far
/// it has come, like those of a section.
/// </param>
/// <param name="Account">Whose data it is, if it is that of an account. Otherwise 0.</param>
/// <param name="Start">Where every list begins. It names the Server if it is the export of one.</param>
internal sealed record ExportContent(
    IReadOnlyList<ExportSection> Sections,
    string FilesSql,
    long Account,
    ExportPosition Start);
