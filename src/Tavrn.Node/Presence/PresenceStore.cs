using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Presence;

/// <summary>SQL for who wants to look offline.</summary>
internal static class PresenceStore
{
    private const string HideSql = """
        UPDATE accounts SET hides_online_status = $isHidden
        WHERE account_id = $account AND hides_online_status <> $isHidden
        """;

    private const string ListVisibleSql = """
        SELECT account_id FROM accounts
        WHERE account_id IN (SELECT value FROM json_each($accounts)) AND hides_online_status = 0
        """;

    /// <returns>False if nothing has changed.</returns>
    public static bool Hide(SqliteConnection connection, AccountId account, bool isHidden)
    {
        return connection.Run(HideSql, ("$account", account.Value), ("$isHidden", isHidden ? 1 : 0)) == 1;
    }

    /// <summary>Returns those of the accounts that do not hide their online status.</summary>
    public static HashSet<AccountId> FindVisible(SqliteConnection connection, IReadOnlyCollection<AccountId> accounts)
    {
        // SQLite takes no lists as values, but it can read one from a text.
        string list = string.Join(
            ',',
            accounts.Select(account => account.Value.ToString(CultureInfo.InvariantCulture)));
        return
        [
            .. connection.ReadAll(
                ListVisibleSql,
                reader => new AccountId(reader.GetInt64(0)),
                ("$accounts", $"[{list}]")),
        ];
    }
}
