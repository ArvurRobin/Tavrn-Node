namespace Tavrn.Node.Exports;

/// <summary>One kind of data in the export of an account.</summary>
/// <param name="Name">How the list is called in the file.</param>
/// <param name="Sql">
/// Reads the entries after "$server" and "$item", which are its first two columns. They are not part of the file, and
/// let long lists be read in several parts. All other columns get the name that they have in the query, and the name
/// also decides how the value is written, see <see cref="ExportWriter"/>.
/// </param>
/// <param name="IsLong">Whether the list has to be read in parts.</param>
internal sealed record ExportSection(string Name, string Sql, bool IsLong = false);
