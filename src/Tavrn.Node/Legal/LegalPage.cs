using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Legal;

/// <summary>The legal information page of the Node: contact, privacy notice and basic rules.</summary>
internal sealed class LegalPage
{
    private readonly Database _database;

    // Finished in memory, a few kilobytes. Strangers can ask for the page as often as they like, and it rarely changes.
    private volatile byte[] _html = [];

    public LegalPage(Database database)
    {
        _database = database;
    }

    public ReadOnlyMemory<byte> Html => _html;

    /// <summary>Builds the page from the database. Must run before the first request arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _html = LegalPageTemplate.Fill(await _database.ReadAsync(LegalStore.Read, cancellationToken));
    }

    /// <param name="information">Must be tidy, see <see cref="LegalInformation.Tidy"/>.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task SaveAsync(LegalInformation information, CancellationToken cancellationToken)
    {
        await _database.WriteAsync(connection => LegalStore.Write(connection, information), cancellationToken);
        _html = LegalPageTemplate.Fill(information);
    }
}
