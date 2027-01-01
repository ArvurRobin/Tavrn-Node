using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.SignUp;

/// <summary>Keeps the choices about new accounts in the settings of the Node.</summary>
internal static class SignUpSettingsStore
{
    private const string Mode = "sign_up_mode";
    private const string NeedsApproval = "sign_up_needs_approval";
    private const string MinimumAge = "minimum_age";
    private const string AllowsServerInvites = "server_invites_create_accounts";

    /// <summary>Returns the stored choices, or the default if there are none yet.</summary>
    public static SignUpSettings Read(SqliteConnection connection)
    {
        string? mode = NodeSettingsTable.Read(connection, Mode);
        return mode is null
            ? SignUpSettings.Default
            : new SignUpSettings(
                Enum.Parse<SignUpMode>(mode),
                bool.Parse(NodeSettingsTable.Read(connection, NeedsApproval)!),
                int.Parse(NodeSettingsTable.Read(connection, MinimumAge)!, CultureInfo.InvariantCulture),

                // Missing if the choices were last saved before there were Servers.
                NodeSettingsTable.Read(connection, AllowsServerInvites) == bool.TrueString);
    }

    /// <returns>How many rows changed.</returns>
    public static int Write(SqliteConnection connection, SignUpSettings settings)
    {
        string age = settings.MinimumAge.ToString(CultureInfo.InvariantCulture);
        return NodeSettingsTable.Write(connection, Mode, settings.Mode.ToString())
            + NodeSettingsTable.Write(connection, NeedsApproval, settings.NeedsApproval.ToString())
            + NodeSettingsTable.Write(connection, MinimumAge, age)
            + NodeSettingsTable.Write(connection, AllowsServerInvites, settings.AllowsServerInvites.ToString());
    }
}
