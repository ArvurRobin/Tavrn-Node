using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.ActionLogs;

namespace Tavrn.Node.Accounts;

/// <summary>Lets only Node Admins change something, and writes it into the log of the Node.</summary>
internal static class NodeAdminChanges
{
    /// <summary>
    /// Makes a change if the actor is a Node Admin. That is checked within the change itself, so the right cannot be
    /// lost in between.
    /// </summary>
    /// <param name="database">Where to make it.</param>
    /// <param name="entry">What the log says about it. Nothing is written if the change was refused.</param>
    /// <param name="time">The clock.</param>
    /// <param name="change">The change, which tells whether it was possible.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public static async Task<AccountActionError> WriteForNodeAdminAsync(
        this Database database,
        ActionEntry entry,
        TimeProvider time,
        Func<SqliteConnection, AccountActionError> change,
        CancellationToken cancellationToken)
    {
        return await database.WriteAsync(
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, entry.Actor))
                {
                    return AccountActionError.NotAllowed;
                }

                AccountActionError error = change(connection);
                if (error == AccountActionError.None)
                {
                    connection.LogForNode(entry, time);
                }

                return error;
            },
            cancellationToken);
    }

    /// <summary>
    /// Makes a change if the actor is a Node Admin. It returns false if what it should change does not exist.
    /// </summary>
    /// <inheritdoc cref="WriteForNodeAdminAsync(Database, ActionEntry, TimeProvider, Func{SqliteConnection,
    /// AccountActionError}, CancellationToken)" />
    public static Task<AccountActionError> WriteForNodeAdminAsync(
        this Database database,
        ActionEntry entry,
        TimeProvider time,
        Func<SqliteConnection, bool> tryChange,
        CancellationToken cancellationToken)
    {
        return database.WriteForNodeAdminAsync(
            entry,
            time,
            connection => tryChange(connection) ? AccountActionError.None : AccountActionError.NotFound,
            cancellationToken);
    }

    /// <summary>Writes into the log of the Node. Must happen within the same change as the action.</summary>
    public static void LogForNode(this SqliteConnection connection, ActionEntry entry, TimeProvider time)
    {
        ActionEntry complete = entry with { IsByNodeAdmin = true };
        ActionLogStore.Add(connection, server: null, complete, time.GetUtcNow().ToUnixTimeMilliseconds());
    }
}
