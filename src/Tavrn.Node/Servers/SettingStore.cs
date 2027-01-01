using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>SQL for the settings that Node Admins limit, and the one place that works out which value counts.</summary>
internal static class SettingStore
{
    private const string ReadRuleSql = """
        SELECT default_value, lowest, highest FROM server_setting_rules WHERE setting = $setting
        """;

    private const string SetRuleSql = """
        INSERT OR REPLACE INTO server_setting_rules (setting, default_value, lowest, highest)
        VALUES ($setting, $default, $lowest, $highest)
        """;

    private const string FindLimitSql = """
        SELECT highest FROM server_limits WHERE server_number = $server AND setting = $setting
        """;

    private const string SetLimitSql = """
        INSERT OR REPLACE INTO server_limits (server_number, setting, highest) VALUES ($server, $setting, $highest)
        """;

    private const string RemoveLimitSql = """
        DELETE FROM server_limits WHERE server_number = $server AND setting = $setting
        """;

    private const string FindValueSql = """
        SELECT value FROM server_settings WHERE server_number = $server AND setting = $setting
        """;

    private const string SetValueSql = """
        INSERT OR REPLACE INTO server_settings (server_number, setting, value) VALUES ($server, $setting, $value)
        """;

    private const string RemoveValueSql = """
        DELETE FROM server_settings WHERE server_number = $server AND setting = $setting
        """;

    /// <summary>Returns what counts for all Servers.</summary>
    public static SettingRule ReadRule(SqliteConnection connection, ServerSetting setting)
    {
        return connection.ReadFirst(
            ReadRuleSql,
            reader => new SettingRule(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)),
            ("$setting", (long)setting)) ?? SettingRules.GetInitial(setting);
    }

    public static void SetRule(SqliteConnection connection, ServerSetting setting, SettingRule rule)
    {
        connection.Run(
            SetRuleSql,
            ("$setting", (long)setting),
            ("$default", rule.Default),
            ("$lowest", rule.Lowest),
            ("$highest", rule.Highest));
    }

    /// <summary>Returns the own limit of a Server, or nothing if it has the same as all others.</summary>
    public static long? FindLimit(SqliteConnection connection, ServerNumber server, ServerSetting setting)
    {
        return connection.ReadValue(FindLimitSql, ("$server", server.Value), ("$setting", (long)setting)) as long?;
    }

    /// <param name="connection">The connection of the change.</param>
    /// <param name="server">Which Server.</param>
    /// <param name="setting">Which setting.</param>
    /// <param name="highest">Nothing gives the Server the same limit as all others.</param>
    public static void SetLimit(
        SqliteConnection connection,
        ServerNumber server,
        ServerSetting setting,
        long? highest)
    {
        if (highest is null)
        {
            connection.Run(RemoveLimitSql, ("$server", server.Value), ("$setting", (long)setting));
            return;
        }

        connection.Run(
            SetLimitSql,
            ("$server", server.Value),
            ("$setting", (long)setting),
            ("$highest", highest));
    }

    /// <param name="connection">The connection of the change.</param>
    /// <param name="server">Which Server.</param>
    /// <param name="setting">Which setting.</param>
    /// <param name="value">Nothing goes back to the default of the Node.</param>
    public static void SetValue(
        SqliteConnection connection,
        ServerNumber server,
        ServerSetting setting,
        long? value)
    {
        if (value is null)
        {
            connection.Run(RemoveValueSql, ("$server", server.Value), ("$setting", (long)setting));
            return;
        }

        connection.Run(SetValueSql, ("$server", server.Value), ("$setting", (long)setting), ("$value", value));
    }

    /// <summary>
    /// Works out what counts for a Server: what it has chosen, or else the default, but never outside the limits.
    /// </summary>
    public static SettingValue Read(SqliteConnection connection, ServerNumber server, ServerSetting setting)
    {
        SettingRule rule = ReadRule(connection, setting);
        long highest = FindLimit(connection, server, setting) ?? rule.Highest;

        // An own limit can be below what all others must have at least.
        long lowest = Math.Min(rule.Lowest, highest);
        object? chosen = connection.ReadValue(
            FindValueSql,
            ("$server", server.Value),
            ("$setting", (long)setting));
        return new SettingValue
        {
            Setting = setting,
            Value = (uint)Math.Clamp(chosen as long? ?? rule.Default, lowest, highest),
            IsChosen = chosen is not null,
            Lowest = (uint)lowest,
            Highest = (uint)highest,
        };
    }
}
