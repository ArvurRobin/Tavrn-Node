using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Protocol;

namespace Tavrn.Node.Events;

/// <summary>
/// Remembers which changes apps have asked for, and the only place with its SQL. An app whose connection breaks before
/// the reply arrives cannot know whether the change was made, so it asks again with the same ID.
/// </summary>
internal static class HandledActions
{
    // An app that was away for longer loads everything anew, and sees then whether the change was made.
    private static readonly TimeSpan s_lifetime = EventLog.Lifetime;

    private const string FindSql =
        "SELECT outcome FROM handled_actions WHERE account_id = $account AND action_id = $action";

    private const string AddSql = """
        INSERT INTO handled_actions (account_id, action_id, outcome, handled_at)
        VALUES ($account, $action, $outcome, $now)
        """;

    private const string RemoveOldSql = "DELETE FROM handled_actions WHERE handled_at <= $latest";

    /// <summary>Returns what came out of the action, or nothing if it was not handled yet.</summary>
    /// <param name="connection">
    /// The connection of the change. A connection for reading could miss an action that is being saved right now.
    /// </param>
    /// <param name="account">Who asks. The actions of others are never found.</param>
    /// <param name="action">Which action.</param>
    public static long? Find(SqliteConnection connection, AccountId account, ActionId action)
    {
        return connection.ReadValue(FindSql, ("$account", account.Value), ("$action", action.ToByteArray())) as long?;
    }

    /// <summary>Remembers an action. Must happen within the same change as what the action does.</summary>
    public static void Add(
        SqliteConnection connection,
        AccountId account,
        ActionId action,
        long outcome,
        DateTimeOffset now)
    {
        connection.Run(
            AddSql,
            ("$account", account.Value),
            ("$action", action.ToByteArray()),
            ("$outcome", outcome),
            ("$now", now.ToUnixTimeMilliseconds()));
    }

    /// <returns>How many actions were forgotten.</returns>
    public static int RemoveOld(SqliteConnection connection, DateTimeOffset now)
    {
        return connection.Run(RemoveOldSql, ("$latest", (now - s_lifetime).ToUnixTimeMilliseconds()));
    }
}
