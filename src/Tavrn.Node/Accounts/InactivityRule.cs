using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Accounts;

/// <summary>After how many months without use an account is deleted. Node Admins can change the number.</summary>
internal static class InactivityRule
{
    /// <summary>Used until a Node Admin chooses another number.</summary>
    public const int DefaultMonths = 24;

    // Shorter than a long holiday or an illness would delete accounts that people still want.
    private const int FewestMonths = 6;
    private const int MostMonths = 120;

    private const string Key = "inactive_months";

    public static bool IsAllowed(int months)
    {
        return months is >= FewestMonths and <= MostMonths;
    }

    public static int Read(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, Key);
        return stored is null ? DefaultMonths : int.Parse(stored, CultureInfo.InvariantCulture);
    }

    /// <param name="connection">The connection of the change.</param>
    /// <param name="months">Must be allowed, see <see cref="IsAllowed"/>.</param>
    /// <returns>How many rows changed.</returns>
    public static int Write(SqliteConnection connection, int months)
    {
        return NodeSettingsTable.Write(connection, Key, months.ToString(CultureInfo.InvariantCulture));
    }
}
