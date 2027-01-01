using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.SignUp;

/// <summary>Knows the current choices about new accounts, without asking the database for each visitor.</summary>
internal sealed class SignUpPolicy
{
    private readonly Database _database;
    private volatile SignUpSettings _current = SignUpSettings.Default;

    public SignUpPolicy(Database database)
    {
        _database = database;
    }

    public SignUpSettings Current => _current;

    /// <summary>Must run before the first request arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _current = await _database.ReadAsync(SignUpSettingsStore.Read, cancellationToken);
    }

    /// <param name="settings">Must be allowed, see <see cref="SignUpSettings.IsAllowed"/>.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <param name="alongside">Also runs within the change, for example to write it into the log.</param>
    public async Task SaveAsync(
        SignUpSettings settings,
        CancellationToken cancellationToken,
        Action<SqliteConnection>? alongside = null)
    {
        await _database.WriteAsync(
            connection =>
            {
                alongside?.Invoke(connection);
                return SignUpSettingsStore.Write(connection, settings);
            },
            cancellationToken);
        _current = settings;
    }
}
