namespace Tavrn.Node.Chat;

/// <summary>A search in the form that the index understands.</summary>
/// <param name="Words">The words and the Server, see <see cref="SearchWords"/>.</param>
/// <param name="Channels">The channels where the person can read, as a JSON list.</param>
/// <param name="Author">Only messages of this account, or 0.</param>
/// <param name="Before">Only messages before this one.</param>
internal sealed record SearchQuery(string Words, string Channels, long Author, long Before);
